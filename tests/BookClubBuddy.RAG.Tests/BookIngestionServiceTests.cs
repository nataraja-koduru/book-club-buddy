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
        store.StoredChunks.Add(StoredChunk(chunks[0], fingerprint, identity, "active"));
        var (service, _) = CreateService(document, chunks, embedder, store, settings);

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
        var (service, _) = CreateService(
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
        var (service, manifestStore) = CreateService(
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
        Assert.AreEqual(1, manifestStore.Manifests.Count);
        Assert.AreEqual(IngestionRunStatus.DryRun, manifestStore.Manifests[0].Status);
        Assert.AreEqual(1, manifestStore.Manifests[0].ExpectedChunks.Count);
    }

    [TestMethod]
    public async Task ExecuteAsync_RepairsMissingStoredChunkEvenWhenFingerprintMatches()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var identity = new EmbeddingModelIdentity("embedding-model", "digest-1");
        var settings = new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 };
        var fingerprint = IngestionFingerprint.Create(
            document,
            new ChunkingOptions(settings.TargetTokens, settings.OverlapTokens),
            identity);
        var embedder = new FakeEmbeddingGenerator(identity);
        var store = new FakeBookChunkStore { ActiveFingerprint = fingerprint };
        var (service, _) = CreateService(document, chunks, embedder, store, settings);

        var result = await service.ExecuteAsync(
            new IngestBookRequest("book.txt", document.Metadata),
            CancellationToken.None);

        Assert.AreEqual(IngestStatus.Ingested, result.Status);
        Assert.AreEqual(1, result.Reconciliation?.MissingChunkCount);
        Assert.AreEqual(1, embedder.GenerateCount);
        Assert.AreEqual(1, store.StoredChunks.Count);
        Assert.AreEqual("active", store.StoredChunks[0].GenerationState);
    }

    [TestMethod]
    public async Task Reconcile_DetectsDriftWithoutWritingVectors()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var identity = new EmbeddingModelIdentity("embedding-model", "digest-1");
        var embedder = new FakeEmbeddingGenerator(identity);
        var store = new FakeBookChunkStore();
        var (service, manifestStore) = CreateService(
            document,
            chunks,
            embedder,
            store,
            new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 });

        var result = await service.ExecuteAsync(
            new ReconcileBookRequest("book.txt", document.Metadata, Apply: false),
            CancellationToken.None);

        Assert.AreEqual(IngestStatus.DriftDetected, result.Status);
        Assert.AreEqual(1, result.Reconciliation?.MissingChunkCount);
        Assert.AreEqual(0, embedder.GenerateCount);
        Assert.AreEqual(0, store.StageCount);
        Assert.AreEqual(IngestionRunStatus.DriftDetected, manifestStore.Manifests[0].Status);
    }

    [TestMethod]
    public async Task ExecuteAsync_DeletesUnexpectedPointWhenFingerprintIsUnchanged()
    {
        var document = Document();
        var chunks = new[] { Chunk(document.Metadata, 0, "chunk text") };
        var identity = new EmbeddingModelIdentity("embedding-model", "digest-1");
        var settings = new BookIngestionOptions { TargetTokens = 600, OverlapTokens = 75, UpsertBatchSize = 4 };
        var fingerprint = IngestionFingerprint.Create(
            document,
            new ChunkingOptions(settings.TargetTokens, settings.OverlapTokens),
            identity);
        var embedder = new FakeEmbeddingGenerator(identity);
        var store = new FakeBookChunkStore { ActiveFingerprint = fingerprint };
        store.StoredChunks.Add(StoredChunk(chunks[0], fingerprint, identity, "active"));
        store.StoredChunks.Add(StoredChunk(Chunk(document.Metadata, 1, "unexpected text"), fingerprint, identity, "active"));
        var (service, _) = CreateService(document, chunks, embedder, store, settings);

        var result = await service.ExecuteAsync(
            new IngestBookRequest("book.txt", document.Metadata),
            CancellationToken.None);

        Assert.AreEqual(IngestStatus.Ingested, result.Status);
        Assert.AreEqual(1, result.Reconciliation?.UnexpectedChunkCount);
        Assert.AreEqual(0, embedder.GenerateCount);
        Assert.AreEqual(1, store.StoredChunks.Count);
        Assert.AreEqual(chunks[0].ChunkId, store.StoredChunks[0].ChunkId);
    }

    private static (BookIngestionService Service, FakeManifestStore ManifestStore) CreateService(
        BookDocument document,
        IReadOnlyList<BookChunk> chunks,
        FakeEmbeddingGenerator embedder,
        FakeBookChunkStore store,
        BookIngestionOptions settings)
    {
        var manifestStore = new FakeManifestStore();
        return (new BookIngestionService(
            new FakeDocumentReader(document),
            new FakeChunker(chunks),
            embedder,
            store,
            manifestStore,
            Options.Create(settings),
            NullLogger<BookIngestionService>.Instance), manifestStore);
    }

    private static BookDocument Document()
    {
        var metadata = new BookMetadata("book-1", "Title", "Author", null, null);
        return new BookDocument(metadata, "book.txt", "source-hash", [new DocumentSection("chunk text")]);
    }

    private static BookChunk Chunk(BookMetadata metadata, int index, string text) =>
        new(metadata, $"{metadata.BookId}:{index:D6}", index, text, "content-hash", null, null, null, null, null);

    private static StoredBookChunk StoredChunk(
        BookChunk chunk,
        string fingerprint,
        EmbeddingModelIdentity identity,
        string state) =>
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
            fingerprint,
            fingerprint,
            state,
            identity.Model,
            identity.Version);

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
        public List<StoredBookChunk> StoredChunks { get; } = [];

        public string? ActiveFingerprint { get; set; }

        public Exception? StageException { get; set; }

        public int GetActiveCount { get; private set; }

        public int StageCount { get; private set; }

        public int CommitCount { get; private set; }

        public int AbandonCount { get; private set; }

        public Task<IReadOnlyList<StoredBookChunk>> GetBookChunksAsync(
            string bookId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredBookChunk>>(StoredChunks.ToArray());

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

            foreach (var item in batch)
            {
                StoredChunks.RemoveAll(chunk =>
                    chunk.GenerationId == generationId &&
                    chunk.ChunkId == item.Chunk.ChunkId);
                StoredChunks.Add(StoredChunk(
                    item.Chunk,
                    generationFingerprint,
                    new EmbeddingModelIdentity(item.Embedding.Model, item.Embedding.Version),
                    "staged"));
            }

            return Task.CompletedTask;
        }

        public Task CommitGenerationAsync(string bookId, string generationId, CancellationToken cancellationToken)
        {
            CommitCount++;
            StoredChunks.RemoveAll(chunk => chunk.GenerationId != generationId);
            for (var index = 0; index < StoredChunks.Count; index++)
            {
                StoredChunks[index] = StoredChunks[index] with { GenerationState = "active" };
            }

            ActiveFingerprint = generationId;
            return Task.CompletedTask;
        }

        public Task AbandonGenerationAsync(string bookId, string generationId, CancellationToken cancellationToken)
        {
            AbandonCount++;
            StoredChunks.RemoveAll(chunk => chunk.GenerationId == generationId && chunk.GenerationState == "staged");
            return Task.CompletedTask;
        }

        public Task DeleteUnexpectedPointsAsync(
            string bookId,
            string generationId,
            IReadOnlyList<string> expectedChunkIds,
            CancellationToken cancellationToken)
        {
            var expectedIds = expectedChunkIds.ToHashSet(StringComparer.Ordinal);
            StoredChunks.RemoveAll(chunk =>
                chunk.GenerationId == generationId &&
                !expectedIds.Contains(chunk.ChunkId));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeManifestStore : IIngestionManifestStore
    {
        public List<IngestionManifest> Manifests { get; } = [];

        public Task<string> SaveAsync(IngestionManifest manifest, CancellationToken cancellationToken)
        {
            var index = Manifests.FindIndex(existing => existing.RunId == manifest.RunId);
            if (index >= 0)
            {
                Manifests[index] = manifest;
            }
            else
            {
                Manifests.Add(manifest);
            }

            return Task.FromResult($"manifest-{manifest.RunId:N}.json");
        }
    }
}
