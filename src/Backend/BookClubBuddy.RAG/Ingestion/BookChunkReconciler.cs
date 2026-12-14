using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.RAG.Ingestion;

public static class BookChunkReconciler
{
    public static BookReconciliationReport Compare(
        IReadOnlyList<BookChunk> expected,
        IReadOnlyList<StoredBookChunk> stored,
        string generationFingerprint,
        EmbeddingModelIdentity embeddingModel)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentException.ThrowIfNullOrWhiteSpace(generationFingerprint);
        ArgumentNullException.ThrowIfNull(embeddingModel);

        var currentGeneration = stored
            .Where(chunk =>
                chunk.GenerationId.Equals(generationFingerprint, StringComparison.Ordinal) &&
                chunk.GenerationFingerprint.Equals(generationFingerprint, StringComparison.Ordinal) &&
                chunk.GenerationState.Equals("active", StringComparison.Ordinal))
            .ToArray();
        var currentById = currentGeneration
            .GroupBy(static chunk => chunk.ChunkId, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.ToArray(), StringComparer.Ordinal);
        var expectedIds = expected.Select(static chunk => chunk.ChunkId).ToHashSet(StringComparer.Ordinal);
        var differences = new List<BookChunkDifference>();
        var missingCount = 0;
        var mismatchCount = 0;

        foreach (var chunk in expected)
        {
            if (!currentById.TryGetValue(chunk.ChunkId, out var matches))
            {
                missingCount++;
                differences.Add(new BookChunkDifference("missing", chunk.ChunkId, "No active Qdrant point matches this expected chunk."));
                continue;
            }

            if (matches.Length > 1)
            {
                mismatchCount++;
                differences.Add(new BookChunkDifference("duplicate", chunk.ChunkId, $"{matches.Length} active points share this chunk ID."));
                continue;
            }

            if (!Matches(chunk, matches[0], embeddingModel))
            {
                mismatchCount++;
                differences.Add(new BookChunkDifference("mismatch", chunk.ChunkId, "Stored hash, source span, metadata, or embedding identity differs."));
            }
        }

        var unexpected = currentGeneration.Where(chunk => !expectedIds.Contains(chunk.ChunkId)).ToArray();
        foreach (var chunk in unexpected)
        {
            differences.Add(new BookChunkDifference("unexpected", chunk.ChunkId, "Active Qdrant point is not present in the disk source."));
        }

        var nonActive = stored
            .Where(chunk =>
                !chunk.GenerationId.Equals(generationFingerprint, StringComparison.Ordinal) ||
                !chunk.GenerationFingerprint.Equals(generationFingerprint, StringComparison.Ordinal) ||
                !chunk.GenerationState.Equals("active", StringComparison.Ordinal))
            .ToArray();
        foreach (var chunk in nonActive)
        {
            differences.Add(new BookChunkDifference(
                chunk.GenerationState.Equals("staged", StringComparison.Ordinal) ? "staged" : "stale-generation",
                chunk.ChunkId,
                $"Point belongs to generation '{chunk.GenerationId}' with state '{chunk.GenerationState}'."));
        }

        return new BookReconciliationReport(
            expected.Count,
            currentGeneration.Length,
            missingCount,
            unexpected.Length,
            mismatchCount,
            nonActive.Length,
            differences);
    }

    public static bool Matches(
        BookChunk expected,
        StoredBookChunk stored,
        EmbeddingModelIdentity embeddingModel) =>
        string.Equals(expected.ChunkId, stored.ChunkId, StringComparison.Ordinal) &&
        expected.ChunkIndex == stored.ChunkIndex &&
        string.Equals(expected.ContentHash, stored.ContentHash, StringComparison.Ordinal) &&
        expected.Text.Length == stored.CharacterCount &&
        expected.SourceStart == stored.SourceStart &&
        expected.SourceEnd == stored.SourceEnd &&
        string.Equals(expected.Book.Title, stored.Title, StringComparison.Ordinal) &&
        string.Equals(expected.Book.Author, stored.Author, StringComparison.Ordinal) &&
        string.Equals(expected.Book.Genre, stored.Genre, StringComparison.Ordinal) &&
        string.Equals(expected.Book.BookType?.ToString().ToLowerInvariant(), stored.BookType, StringComparison.Ordinal) &&
        string.Equals(expected.ChapterId, stored.ChapterId, StringComparison.Ordinal) &&
        string.Equals(expected.ChapterTitle, stored.ChapterTitle, StringComparison.Ordinal) &&
        string.Equals(expected.SectionTitle, stored.SectionTitle, StringComparison.Ordinal) &&
        expected.PageStart == stored.PageStart &&
        expected.PageEnd == stored.PageEnd &&
        string.Equals(embeddingModel.Model, stored.EmbeddingModel, StringComparison.Ordinal) &&
        string.Equals(embeddingModel.Version, stored.EmbeddingVersion, StringComparison.Ordinal);
}
