using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using BookClubBuddy.RAG.Ingestion;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BookClubBuddy.RAG.Tests;

[TestClass]
public sealed class BookIngestionServiceTests
{
    [TestMethod]
    public async Task ExecuteAsync_ReturnsUnchangedWithoutGeneratingEmbeddings()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var settings = new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 };
        var identity = new EmbeddingModelIdentity("embedding-model", "digest-1");
        var fingerprint = IngestionFingerprint.Create(
            document,
            new ChunkingOptions(settings.TargetTokens, settings.OverlapTokens),
            identity);
        var embedder = new FakeEmbeddingGenerator(identity);
        var store = new FakeBookChunkStore { ActiveFingerprint = fingerprint };
        var service = CreateService(document, chunks, embedder, store, settings);

        var result = await service.ExecuteAsync(
            new IngestBookRequest("book.txt", document.Metadata),
            CancellationToken.None);

        Assert.AreEqual(IngestStatus.Unchanged, result.Status);
        Assert.AreEqual(0, embedder.GenerateCount);
        Assert.AreEqual(1, store.CommitCount);
    }

    [TestMethod]
    public async Task ExecuteAsync_AbandonsFailedStagingAndRetainsPriorGeneration()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var embedder = new FakeEmbeddingGenerator(new EmbeddingModelIdentity("embedding-model", "digest-1"));
        var store = new FakeBookChunkStore
        {
            ActiveFingerprint = "last-good",
            StageException = new IOException("Qdrant write failed.")
        };
        var service = CreateService(
            document,
            chunks,
            embedder,
            store,
            new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 });

        await Assert.ThrowsAsync<IOException>(() => service.ExecuteAsync(
            new IngestBookRequest("book.txt", document.Metadata),
            CancellationToken.None));

        Assert.AreEqual(1, store.AbandonCount);
        Assert.AreEqual("last-good", store.ActiveFingerprint);
        Assert.AreEqual(1, embedder.GenerateCount);
    }

    [TestMethod]
    public async Task ExecuteAsync_DryRunDoesNotCallEmbeddingOrStorage()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var embedder = new FakeEmbeddingGenerator(new EmbeddingModelIdentity("embedding-model", "digest-1"));
        var store = new FakeBookChunkStore();
        var service = CreateService(
            document,
            chunks,
            embedder,
            store,
            new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 });

        var result = await service.ExecuteAsync(
            new IngestBookRequest("book.txt", document.Metadata, DryRun: true),
            CancellationToken.None);

        Assert.AreEqual(IngestStatus.DryRun, result.Status);
        Assert.AreEqual(0, embedder.IdentityCount);
        Assert.AreEqual(0, store.GetActiveCount);
        Assert.AreEqual(0, store.StageCount);
    }

    private static BookIngestionService CreateService(
        BookDocument document,
        IReadOnlyList<BookChunk> chunks,
        FakeEmbeddingGenerator embedder,
        FakeBookChunkStore store,
        BookIngestionOptions settings) =>
        new(
            new FakeDocumentReader(document),
            new FakeChunker(chunks),
            embedder,
            store,
            Options.Create(settings),
            NullLogger<BookIngestionService>.Instance);

    private static BookDocument Document()
    {
        var metadata = new BookMetadata("book-1", "Title", "Author", null, null);
        return new BookDocument(metadata, "book.txt", "source-hash", [new DocumentSection("chunk text")]);
    }

    private static BookChunk Chunk(BookMetadata metadata, int index, string text) =>
        new(metadata, $"{metadata.BookId}:{index:D6}", index, text, "content-hash", null, null, null, null, null);

    private sealed class FakeDocumentReader(BookDocument document) : IBookDocumentReader
    {
        public Task<BookDocument> ReadAsync(string path, BookMetadata metadata, CancellationToken cancellationToken) =>
            Task.FromResult(document);
    }

    private sealed class FakeChunker(IReadOnlyList<BookChunk> chunks) : IChunker
    {
        public IReadOnlyList<BookChunk> Chunk(
            BookDocument document,
            ChunkingOptions options,
            CancellationToken cancellationToken) => chunks;
    }

    private sealed class FakeEmbeddingGenerator(EmbeddingModelIdentity identity) : IEmbeddingGenerator
    {
        public int IdentityCount { get; private set; }

        public int GenerateCount { get; private set; }

        public Task<EmbeddingModelIdentity> GetModelIdentityAsync(CancellationToken cancellationToken)
        {
            IdentityCount++;
            return Task.FromResult(identity);
        }

        public Task<GeneratedEmbedding> GenerateAsync(string text, CancellationToken cancellationToken)
        {
            GenerateCount++;
            return Task.FromResult(new GeneratedEmbedding([0.1f, 0.2f], identity.Model, identity.Version));
        }
    }

    private sealed class FakeBookChunkStore : IBookChunkStore
    {
        public string? ActiveFingerprint { get; set; }

        public Exception? StageException { get; set; }

        public int GetActiveCount { get; private set; }

        public int StageCount { get; private set; }

        public int CommitCount { get; private set; }

        public int AbandonCount { get; private set; }

        public Task<string?> GetActiveGenerationFingerprintAsync(string bookId, CancellationToken cancellationToken)
        {
            GetActiveCount++;
            return Task.FromResult(ActiveFingerprint);
        }

        public Task StageBatchAsync(
            string bookId,
            string generationId,
            string generationFingerprint,
            IReadOnlyList<EmbeddedBookChunk> batch,
            CancellationToken cancellationToken)
        {
            StageCount++;
            if (StageException is not null)
            {
                throw StageException;
            }

            return Task.CompletedTask;
        }

        public Task CommitGenerationAsync(string bookId, string generationId, CancellationToken cancellationToken)
        {
            CommitCount++;
            return Task.CompletedTask;
        }

        public Task AbandonGenerationAsync(string bookId, string generationId, CancellationToken cancellationToken)
        {
            AbandonCount++;
            return Task.CompletedTask;
        }
    }
}
