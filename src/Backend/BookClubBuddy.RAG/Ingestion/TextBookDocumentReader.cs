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

        var normalized = normalizer.NormalizeWithSourceSpans(decoded);
        if (string.IsNullOrWhiteSpace(normalized.Text))
        {
            throw new InvalidDataException("The source document contains no text after normalization.");
        }

        var sections = extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
            ? ReadTextSections(normalized.Text, normalized.SourceSpans)
            : ReadMarkdownSections(normalized.Text, normalized.SourceSpans);

        return new BookDocument(
            metadata,
            Path.GetFullPath(path),
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            sections,
            bytes.LongLength,
            decoded.Length);
    }

    private static IReadOnlyList<DocumentSection> ReadTextSections(
        string text,
        IReadOnlyList<SourceCharacterSpan> sourceSpans)
    {
        var sections = new List<DocumentSection>();
        var lines = GetLines(text);
        var currentStart = -1;
        var currentEnd = 0;
        string? chapterId = null;
        string? chapterTitle = null;
        string? sectionTitle = null;

        void Flush()
        {
            if (currentStart >= 0)
            {
                AddSection(text, sourceSpans, currentStart, currentEnd, chapterId, chapterTitle, sectionTitle, sections);
            }

            currentStart = -1;
            currentEnd = 0;
        }

        foreach (var line in lines)
        {
            var match = PlainTextHeadingRegex().Match(line.Text);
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

            if (currentStart < 0)
            {
                currentStart = line.Start;
            }

            currentEnd = line.End;
        }

        Flush();
        return sections;
    }

    private static IReadOnlyList<DocumentSection> ReadMarkdownSections(
        string text,
        IReadOnlyList<SourceCharacterSpan> sourceSpans)
    {
        var lines = GetLines(text);
        var document = Markdown.Parse(text);
        var headings = new List<HeadingInfo>();
        CollectHeadings(document, lines, headings);
        headings.Sort(static (left, right) => left.StartLine.CompareTo(right.StartLine));

        if (headings.Count == 0)
        {
            return [CreateSection(text, sourceSpans, 0, text.Length, null, null, null)];
        }

        var sections = new List<DocumentSection>();
        var currentChapterId = (string?)null;
        var currentChapterTitle = (string?)null;
        var currentSectionTitle = (string?)null;
        var cursor = 0;

        foreach (var heading in headings)
        {
            AddSection(
                text,
                sourceSpans,
                lines,
                cursor,
                heading.StartLine,
                currentChapterId,
                currentChapterTitle,
                currentSectionTitle,
                sections);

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

        AddSection(
            text,
            sourceSpans,
            lines,
            cursor,
            lines.Count,
            currentChapterId,
            currentChapterTitle,
            currentSectionTitle,
            sections);
        return sections;
    }

    private static void CollectHeadings(
        ContainerBlock container,
        IReadOnlyList<SourceLine> sourceLines,
        ICollection<HeadingInfo> headings)
    {
        foreach (var block in container)
        {
            if (block is HeadingBlock heading &&
                heading.Line >= 0 &&
                heading.Line < sourceLines.Count)
            {
                var title = CleanMarkdownHeading(sourceLines[heading.Line].Text);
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
        string text,
        IReadOnlyList<SourceCharacterSpan> sourceSpans,
        IReadOnlyList<SourceLine> lines,
        int start,
        int endExclusive,
        string? chapterId,
        string? chapterTitle,
        string? sectionTitle,
        ICollection<DocumentSection> sections)
    {
        start = Math.Clamp(start, 0, lines.Count);
        endExclusive = Math.Clamp(endExclusive, start, lines.Count);
        if (start < endExclusive)
        {
            AddSection(
                text,
                sourceSpans,
                lines[start].Start,
                lines[endExclusive - 1].End,
                chapterId,
                chapterTitle,
                sectionTitle,
                sections);
        }
    }

    private static void AddSection(
        string text,
        IReadOnlyList<SourceCharacterSpan> sourceSpans,
        int start,
        int end,
        string? chapterId,
        string? chapterTitle,
        string? sectionTitle,
        ICollection<DocumentSection> sections)
    {
        var section = CreateSection(text, sourceSpans, start, end, chapterId, chapterTitle, sectionTitle);
        if (section.Text.Length > 0)
        {
            sections.Add(section);
        }
    }

    private static DocumentSection CreateSection(
        string text,
        IReadOnlyList<SourceCharacterSpan> sourceSpans,
        int start,
        int end,
        string? chapterId,
        string? chapterTitle,
        string? sectionTitle)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, start, text.Length);
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return new DocumentSection(
            text[start..end],
            chapterId,
            chapterTitle,
            sectionTitle,
            SourceSpans: sourceSpans.Skip(start).Take(end - start).ToArray());
    }

    private static IReadOnlyList<SourceLine> GetLines(string text)
    {
        var lines = new List<SourceLine>();
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] != '\n')
            {
                continue;
            }

            lines.Add(new SourceLine(text[start..index], start, index));
            start = index + 1;
        }

        lines.Add(new SourceLine(text[start..], start, text.Length));
        return lines;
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

    private sealed record SourceLine(string Text, int Start, int End);

    private sealed record HeadingInfo(int StartLine, int EndLine, int Level, string Title);
}
