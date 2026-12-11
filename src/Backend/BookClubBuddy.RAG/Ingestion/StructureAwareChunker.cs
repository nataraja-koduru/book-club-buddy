using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.RAG.Ingestion;

public sealed partial class StructureAwareChunker : IChunker
{
    private const double EstimatedTokensPerWord = 1.3;

    public IReadOnlyList<BookChunk> Chunk(
        BookDocument document,
        ChunkingOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        if (options.TargetTokens <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "TargetTokens must be positive.");
        }

        if (options.OverlapTokens < 0 || options.OverlapTokens >= options.TargetTokens)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "OverlapTokens must be non-negative and smaller than TargetTokens.");
        }

        var targetWords = Math.Max(1, (int)Math.Floor(options.TargetTokens / EstimatedTokensPerWord));
        var overlapWords = Math.Min(targetWords - 1, (int)Math.Floor(options.OverlapTokens / EstimatedTokensPerWord));
        var maxNewWords = Math.Max(1, targetWords - overlapWords);
        var chunks = new List<BookChunk>();

        foreach (var section in document.Sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ChunkSection(document.Metadata, section, targetWords, maxNewWords, overlapWords, chunks, cancellationToken);
        }

        return chunks;
    }

    private static void ChunkSection(
        BookMetadata book,
        DocumentSection section,
        int targetWords,
        int maxNewWords,
        int overlapWords,
        ICollection<BookChunk> chunks,
        CancellationToken cancellationToken)
    {
        var current = new List<TextPiece>();
        var currentWordCount = 0;

        void Flush()
        {
            if (current.Count == 0)
            {
                return;
            }

            var text = string.Concat(current.Select(static piece => piece.Separator + piece.Text)).Trim();
            if (text.Length > 0)
            {
                var index = chunks.Count;
                chunks.Add(new BookChunk(
                    book,
                    $"{book.BookId}:{index:D6}",
                    index,
                    text,
                    Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))),
                    section.ChapterId,
                    section.ChapterTitle,
                    section.SectionTitle,
                    section.PageStart,
                    section.PageEnd));
            }
        }

        foreach (var paragraph in ParagraphRegex().Split(section.Text).Where(static paragraph => !string.IsNullOrWhiteSpace(paragraph)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sentenceUnits = SplitIntoUnits(paragraph, maxNewWords);
            var firstUnitInParagraph = true;
            foreach (var unit in sentenceUnits)
            {
                if (currentWordCount > 0 && currentWordCount + unit.WordCount > targetWords)
                {
                    var previous = current.ToArray();
                    Flush();
                    current.Clear();
                    current.AddRange(GetOverlap(previous, overlapWords));
                    currentWordCount = current.Sum(static piece => piece.WordCount);
                }

                var separator = current.Count == 0
                    ? string.Empty
                    : firstUnitInParagraph ? "\n\n" : " ";
                current.Add(new TextPiece(unit.Text, unit.WordCount, separator));
                currentWordCount += unit.WordCount;
                firstUnitInParagraph = false;
            }
        }

        Flush();
    }

    private static IReadOnlyList<TextPiece> SplitIntoUnits(string paragraph, int targetWords)
    {
        var result = new List<TextPiece>();
        foreach (var sentence in SentenceBoundaryRegex().Split(paragraph.Trim()).Where(static sentence => sentence.Length > 0))
        {
            var words = WhitespaceRegex().Split(sentence.Trim()).Where(static word => word.Length > 0).ToArray();
            for (var start = 0; start < words.Length; start += targetWords)
            {
                var slice = words.Skip(start).Take(targetWords).ToArray();
                result.Add(new TextPiece(string.Join(' ', slice), slice.Length, string.Empty));
            }
        }

        return result;
    }

    private static IReadOnlyList<TextPiece> GetOverlap(IReadOnlyList<TextPiece> previous, int overlapWords)
    {
        if (overlapWords == 0)
        {
            return [];
        }

        var result = new LinkedList<TextPiece>();
        var remaining = overlapWords;
        for (var index = previous.Count - 1; index >= 0 && remaining > 0; index--)
        {
            var words = WhitespaceRegex().Split(previous[index].Text).Where(static word => word.Length > 0).ToArray();
            var take = Math.Min(remaining, words.Length);
            var text = string.Join(' ', words.Skip(words.Length - take));
            result.AddFirst(new TextPiece(text, take, " "));
            remaining -= take;
        }

        return result.ToArray();
    }

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant)]
    private static partial Regex ParagraphRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundaryRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    private sealed record TextPiece(string Text, int WordCount, string Separator);
}
