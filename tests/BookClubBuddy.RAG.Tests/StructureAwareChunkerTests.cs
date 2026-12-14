using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using BookClubBuddy.RAG.Ingestion;

namespace BookClubBuddy.RAG.Tests;

[TestClass]
public sealed class StructureAwareChunkerTests
{
    [TestMethod]
    public void Chunk_KeepsSectionBoundariesAndStableChunkIdentity()
    {
        var document = new BookDocument(
            new BookMetadata("book-1", "Title", "Author", null, null),
            "book.txt",
            "source-hash",
            [
                new DocumentSection("One two three. Four five six. Seven eight nine.", "chapter-1", "Chapter 1"),
                new DocumentSection("Other section words.", "chapter-2", "Chapter 2")
            ]);

        var chunker = new StructureAwareChunker();
        var options = new ChunkingOptions(TargetTokens: 8, OverlapTokens: 2);
        var firstRun = chunker.Chunk(document, options, CancellationToken.None);
        var secondRun = chunker.Chunk(document, options, CancellationToken.None);

        Assert.IsTrue(firstRun.Count >= 3);
        CollectionAssert.AreEqual(
            firstRun.Select(chunk => chunk.ChunkId).ToArray(),
            secondRun.Select(chunk => chunk.ChunkId).ToArray());
        CollectionAssert.AreEqual(
            firstRun.Select(chunk => chunk.ContentHash).ToArray(),
            secondRun.Select(chunk => chunk.ContentHash).ToArray());
        Assert.IsTrue(firstRun.Any(chunk => chunk.ChapterId == "chapter-1"));
        Assert.IsTrue(firstRun.Any(chunk => chunk.ChapterId == "chapter-2"));
        Assert.IsFalse(firstRun.Any(chunk =>
            chunk.ChapterId == "chapter-1" && chunk.Text.Contains("Other section", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Chunk_RejectsInvalidTargetAndOverlap()
    {
        var document = new BookDocument(
            new BookMetadata("book-1", "Title", "Author", null, null),
            "book.txt",
            "source-hash",
            [new DocumentSection("Some text.")]);
        var chunker = new StructureAwareChunker();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            chunker.Chunk(document, new ChunkingOptions(0, 0), CancellationToken.None));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            chunker.Chunk(document, new ChunkingOptions(4, 4), CancellationToken.None));
    }

    [TestMethod]
    public async Task Chunk_ReportsDecodedSourceRangesIncludingOverlap()
    {
        const string source = "# Title\r\n\r\none two three four five six seven";
        using var file = new TemporaryTextFile(".md", source);
        var document = await new TextBookDocumentReader(new TextNormalizer())
            .ReadAsync(file.Path, new BookMetadata("book-1", "Title", "Author", null, null), CancellationToken.None);

        var chunks = new StructureAwareChunker().Chunk(
            document,
            new ChunkingOptions(TargetTokens: 8, OverlapTokens: 2),
            CancellationToken.None);

        Assert.AreEqual(2, chunks.Count);
        Assert.AreEqual(source.IndexOf("one", StringComparison.Ordinal), chunks[0].SourceStart);
        Assert.AreEqual(source.IndexOf("five", StringComparison.Ordinal) + "five".Length, chunks[0].SourceEnd);
        Assert.AreEqual(source.IndexOf("five", StringComparison.Ordinal), chunks[1].SourceStart);
        Assert.AreEqual(source.IndexOf("seven", StringComparison.Ordinal) + "seven".Length, chunks[1].SourceEnd);
        Assert.AreEqual("five six seven", chunks[1].Text);
    }
}
