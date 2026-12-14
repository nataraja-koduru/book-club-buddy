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
                var firstWord = current[0].Words[0];
                var lastWord = current[^1].Words[^1];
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
                    section.PageEnd,
                    firstWord.SourceStart,
                    lastWord.SourceEnd));
            }
        }

        var paragraphStart = 0;
        foreach (Match separator in ParagraphRegex().Matches(section.Text))
        {
            AddParagraph(paragraphStart, separator.Index);
            paragraphStart = separator.Index + separator.Length;
        }

        AddParagraph(paragraphStart, section.Text.Length);
        Flush();

        void AddParagraph(int start, int end)
        {
            while (start < end && char.IsWhiteSpace(section.Text[start]))
            {
                start++;
            }

            while (end > start && char.IsWhiteSpace(section.Text[end - 1]))
            {
                end--;
            }

            if (start == end)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var paragraphText = section.Text[start..end];
            var sentenceStart = 0;
            foreach (Match separator in SentenceBoundaryRegex().Matches(paragraphText))
            {
                AddSentence(start + sentenceStart, start + separator.Index);
                sentenceStart = separator.Index + separator.Length;
            }

            AddSentence(start + sentenceStart, end);

            void AddSentence(int sentenceStartIndex, int sentenceEndIndex)
            {
                var sentenceText = section.Text[sentenceStartIndex..sentenceEndIndex];
                var words = WordRegex().Matches(sentenceText)
                    .Select(match => CreateWord(section, match, sentenceStartIndex))
                    .ToArray();
                for (var offset = 0; offset < words.Length; offset += maxNewWords)
                {
                    var unitWords = words.Skip(offset).Take(maxNewWords).ToArray();
                    var unit = new TextPiece(unitWords, string.Empty);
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
                        : offset == 0 && sentenceStartIndex == start ? "\n\n" : " ";
                    current.Add(unit with { Separator = separator });
                    currentWordCount += unit.WordCount;
                }
            }
        }
    }

    private static WordSpan CreateWord(DocumentSection section, Match match, int baseOffset)
    {
        var sourceSpans = section.SourceSpans;
        if (sourceSpans is null || sourceSpans.Count != section.Text.Length)
        {
            return new WordSpan(match.Value, null, null);
        }

        var sourceStartIndex = baseOffset + match.Index;
        var firstSpan = sourceSpans[sourceStartIndex];
        var lastSpan = sourceSpans[sourceStartIndex + match.Length - 1];
        return new WordSpan(match.Value, firstSpan.Start, lastSpan.End);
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
            var words = previous[index].Words;
            var take = Math.Min(remaining, words.Count);
            result.AddFirst(new TextPiece(words.Skip(words.Count - take).ToArray(), " "));
            remaining -= take;
        }

        return result.ToArray();
    }

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant)]
    private static partial Regex ParagraphRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundaryRegex();

    [GeneratedRegex(@"\S+", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    private sealed record WordSpan(string Text, int? SourceStart, int? SourceEnd);

    private sealed record TextPiece(IReadOnlyList<WordSpan> Words, string Separator)
    {
        public int WordCount => Words.Count;

        public string Text => string.Join(' ', Words.Select(static word => word.Text));
    }
}
