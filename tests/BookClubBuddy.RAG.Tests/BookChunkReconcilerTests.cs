using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using BookClubBuddy.RAG.Ingestion;

namespace BookClubBuddy.RAG.Tests;

[TestClass]
public sealed class BookChunkReconcilerTests
{
    [TestMethod]
    public void Compare_ReportsMissingUnexpectedAndStalePoints()
    {
        var book = new BookMetadata("book-1", "Title", "Author", "History", BookType.Nonfiction);
        var expected = new[]
        {
            Chunk(book, 0, "expected text"),
            Chunk(book, 1, "another expected chunk")
        };
        var model = new EmbeddingModelIdentity("model", "digest");
        var stored = new[]
        {
            Stored(expected[0], model, "active", "generation-1", "fingerprint-1"),
            Stored(Chunk(book, 3, "unexpected text"), model, "active", "generation-1", "fingerprint-1"),
            Stored(Chunk(book, 4, "staged text"), model, "staged", "generation-2", "fingerprint-2")
        };

        var report = BookChunkReconciler.Compare(expected, stored, "fingerprint-1", model);

        Assert.AreEqual(2, report.ExpectedChunkCount);
        Assert.AreEqual(2, report.ActualActiveChunkCount);
        Assert.AreEqual(1, report.MissingChunkCount);
        Assert.AreEqual(1, report.UnexpectedChunkCount);
        Assert.AreEqual(1, report.NonActiveChunkCount);
        Assert.IsFalse(report.IsConsistent);
    }

    [TestMethod]
    public void Compare_ReportsMismatchedMetadataForMatchingChunkId()
    {
        var book = new BookMetadata("book-1", "Title", "Author", null, null);
        var expected = Chunk(book, 0, "expected text");
        var stored = Stored(expected with { SourceStart = 100 }, new EmbeddingModelIdentity("model", "digest"),
            "active", "fingerprint", "fingerprint");

        var report = BookChunkReconciler.Compare(
            [expected],
            [stored],
            "fingerprint",
            new EmbeddingModelIdentity("model", "digest"));

        Assert.AreEqual(1, report.MismatchedChunkCount);
        Assert.AreEqual("mismatch", report.Differences.Single().Kind);
    }

    private static BookChunk Chunk(BookMetadata book, int index, string text) =>
        new(book, $"{book.BookId}:{index:D6}", index, text, $"hash-{index}", null, null, null, null, null,
            index * 10, index * 10 + text.Length);

    private static StoredBookChunk Stored(
        BookChunk chunk,
        EmbeddingModelIdentity model,
        string state,
        string generationId,
        string fingerprint) =>
        new(
            Guid.NewGuid(),
            chunk.Book.Title,
            chunk.Book.Author,
            chunk.Book.Genre,
            chunk.Book.BookType?.ToString().ToLowerInvariant(),
            chunk.ChunkId,
            chunk.ChunkIndex,
            chunk.ContentHash,
            chunk.SourceStart,
            chunk.SourceEnd,
            chunk.Text.Length,
            chunk.ChapterId,
            chunk.ChapterTitle,
            chunk.SectionTitle,
            chunk.PageStart,
            chunk.PageEnd,
            generationId,
            fingerprint,
            state,
            model.Model,
            model.Version);
}
