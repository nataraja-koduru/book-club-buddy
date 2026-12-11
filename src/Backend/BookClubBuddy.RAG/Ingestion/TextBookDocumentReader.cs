using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using Markdig;
using Markdig.Syntax;

namespace BookClubBuddy.RAG.Ingestion;

public sealed partial class TextBookDocumentReader(TextNormalizer normalizer) : IBookDocumentReader
{
    public async Task<BookDocument> ReadAsync(
        string path,
        BookMetadata metadata,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(metadata);

        var extension = Path.GetExtension(path);
        if (!extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".md", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"Unsupported book file extension '{extension}'. Use .txt, .md, or .markdown.");
        }

        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        string decoded;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                detectEncodingFromByteOrderMarks: true);
            decoded = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"The file '{path}' is not valid text.", exception);
        }

        var normalized = normalizer.Normalize(decoded);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new InvalidDataException("The source document contains no text after normalization.");
        }

        var sections = extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
            ? ReadTextSections(normalized)
            : ReadMarkdownSections(normalized);

        return new BookDocument(
            metadata,
            Path.GetFullPath(path),
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            sections);
    }

    private static IReadOnlyList<DocumentSection> ReadTextSections(string text)
    {
        var sections = new List<DocumentSection>();
        var currentLines = new List<string>();
        string? chapterId = null;
        string? chapterTitle = null;
        string? sectionTitle = null;

        void Flush()
        {
            var body = string.Join('\n', currentLines).Trim();
            if (body.Length > 0)
            {
                sections.Add(new DocumentSection(body, chapterId, chapterTitle, sectionTitle));
            }

            currentLines.Clear();
        }

        foreach (var line in text.Split('\n'))
        {
            var match = PlainTextHeadingRegex().Match(line);
            if (match.Success)
            {
                Flush();
                var kind = match.Groups["kind"].Value;
                var number = match.Groups["number"].Value;
                var heading = match.Groups["title"].Value.Trim();
                var fallbackTitle = $"{kind} {number}";
                var title = heading.Length == 0 ? fallbackTitle : $"{fallbackTitle}: {heading}";

                if (kind.Equals("Part", StringComparison.OrdinalIgnoreCase))
                {
                    chapterId = $"part-{Slugify(number)}";
                    chapterTitle = title;
                    sectionTitle = null;
                }
                else if (chapterTitle?.StartsWith("Part ", StringComparison.OrdinalIgnoreCase) == true)
                {
                    sectionTitle = title;
                }
                else
                {
                    chapterId = $"chapter-{Slugify(number)}";
                    chapterTitle = title;
                    sectionTitle = null;
                }

                continue;
            }

            currentLines.Add(line);
        }

        Flush();
        return sections;
    }

    private static IReadOnlyList<DocumentSection> ReadMarkdownSections(string text)
    {
        var lines = text.Split('\n');
        var document = Markdown.Parse(text);
        var headings = new List<HeadingInfo>();
        CollectHeadings(document, lines, headings);
        headings.Sort(static (left, right) => left.StartLine.CompareTo(right.StartLine));

        if (headings.Count == 0)
        {
            return [new DocumentSection(text)];
        }

        var sections = new List<DocumentSection>();
        var currentChapterId = (string?)null;
        var currentChapterTitle = (string?)null;
        var currentSectionTitle = (string?)null;
        var cursor = 0;

        foreach (var heading in headings)
        {
            AddSection(lines, cursor, heading.StartLine, currentChapterId, currentChapterTitle, currentSectionTitle, sections);

            if (heading.Level == 1)
            {
                currentChapterId = $"chapter-{Slugify(heading.Title)}";
                currentChapterTitle = heading.Title;
                currentSectionTitle = null;
            }
            else
            {
                currentSectionTitle = heading.Title;
            }

            cursor = heading.EndLine + 1;
        }

        AddSection(lines, cursor, lines.Length, currentChapterId, currentChapterTitle, currentSectionTitle, sections);
        return sections;
    }

    private static void CollectHeadings(
        ContainerBlock container,
        IReadOnlyList<string> sourceLines,
        ICollection<HeadingInfo> headings)
    {
        foreach (var block in container)
        {
            if (block is HeadingBlock heading &&
                heading.Line >= 0 &&
                heading.Line < sourceLines.Count)
            {
                var title = CleanMarkdownHeading(sourceLines[heading.Line]);
                if (title.Length > 0)
                {
                    var endLine = heading.Line + (heading.IsSetext ? 1 : 0);
                    headings.Add(new HeadingInfo(heading.Line, endLine, heading.Level, title));
                }
            }

            if (block is ContainerBlock child)
            {
                CollectHeadings(child, sourceLines, headings);
            }
        }
    }

    private static string CleanMarkdownHeading(string source)
    {
        var title = source.Trim();
        title = MarkdownHeadingPrefixRegex().Replace(title, string.Empty, count: 1);
        title = MarkdownHeadingSuffixRegex().Replace(title, string.Empty, count: 1);
        return title.Trim();
    }

    private static void AddSection(
        IReadOnlyList<string> lines,
        int start,
        int endExclusive,
        string? chapterId,
        string? chapterTitle,
        string? sectionTitle,
        ICollection<DocumentSection> sections)
    {
        start = Math.Clamp(start, 0, lines.Count);
        endExclusive = Math.Clamp(endExclusive, start, lines.Count);
        var body = string.Join('\n', lines.Skip(start).Take(endExclusive - start)).Trim();
        if (body.Length > 0)
        {
            sections.Add(new DocumentSection(body, chapterId, chapterTitle, sectionTitle));
        }
    }

    private static string Slugify(string value)
    {
        var slug = NonSlugCharactersRegex()
            .Replace(value.Trim().ToLowerInvariant(), "-")
            .Trim('-');
        return slug.Length == 0 ? "untitled" : slug;
    }

    [GeneratedRegex(@"^\s*(?<kind>Chapter|Part)\s+(?<number>\d+|[IVXLCDM]+)(?:\s*[:.\-]\s*(?<title>.*?))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlainTextHeadingRegex();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s*", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownHeadingPrefixRegex();

    [GeneratedRegex(@"\s+#+\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownHeadingSuffixRegex();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonSlugCharactersRegex();

    private sealed record HeadingInfo(int StartLine, int EndLine, int Level, string Title);
}
