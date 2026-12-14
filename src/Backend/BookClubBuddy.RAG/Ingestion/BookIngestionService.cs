using System.Diagnostics;
using BookClubBuddy.Application.Ingestion;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BookClubBuddy.RAG.Ingestion;

public sealed class BookIngestionService(
    IBookDocumentReader documentReader,
    IChunker chunker,
    IEmbeddingGenerator embeddingGenerator,
    IBookChunkStore chunkStore,
    IIngestionManifestStore manifestStore,
    IOptions<BookIngestionOptions> options,
    ILogger<BookIngestionService> logger) : IIngestBook, IReconcileBook
{
    /// <summary>
    /// Builds the expected chunk set for a disk book and ingests it into the active Qdrant generation.
    /// </summary>
    /// <remarks>
    /// Every run writes a manifest. A dry run stops after reading and chunking. A normal run compares
    /// the expected chunks with Qdrant, skips embedding when the active generation is already
    /// consistent, and otherwise embeds missing or mismatched chunks (or the full set when the
    /// fingerprint changed). It stages and commits the generation, removes unexpected points, and
    /// verifies the committed state. If staging fails before commit, the staged generation is
    /// abandoned so the previous complete generation remains active.
    /// </remarks>
    /// <param name="request">Source path, book metadata, and optional dry-run setting.</param>
    /// <param name="cancellationToken">Token used to cancel reading, embedding, or storage operations.</param>
    /// <returns>The ingestion outcome, reconciliation report, and manifest location.</returns>
    public async Task<IngestBookResult> ExecuteAsync(
        IngestBookRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ExecuteCoreAsync(
            request.SourcePath,
            request.Metadata,
            request.DryRun,
            reconcileOnly: false,
            applyRepair: false,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Compares the chunks derived from a disk book with the book's stored Qdrant points.
    /// </summary>
    /// <remarks>
    /// Every run writes a manifest. By default this is read-only: it reports missing, unexpected,
    /// mismatched, duplicate, or stale points without generating embeddings or changing Qdrant.
    /// When repair is requested, it embeds and stages the chunks needed to restore the expected
    /// set, commits the generation, removes unexpected points, and verifies the result.
    /// </remarks>
    /// <param name="request">Source path, book metadata, and whether to apply repairs.</param>
    /// <param name="cancellationToken">Token used to cancel reading, comparison, embedding, or storage operations.</param>
    /// <returns>The reconciliation outcome, difference report, and manifest location.</returns>
    public async Task<IngestBookResult> ExecuteAsync(
        ReconcileBookRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ExecuteCoreAsync(
            request.SourcePath,
            request.Metadata,
            dryRun: false,
            reconcileOnly: true,
            request.Apply,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<IngestBookResult> ExecuteCoreAsync(
        string sourcePath,
        BookClubBuddy.Domain.Books.BookMetadata metadata,
        bool dryRun,
        bool reconcileOnly,
        bool applyRepair,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var stopwatch = Stopwatch.StartNew();
        var chunkingOptions = new ChunkingOptions(options.Value.TargetTokens, options.Value.OverlapTokens);
        var runId = Guid.NewGuid();
        var manifest = new IngestionManifest(
            SchemaVersion: 1,
            RunId: runId,
            StartedAtUtc: DateTimeOffset.UtcNow,
            CompletedAtUtc: null,
            Status: IngestionRunStatus.Started,
            BookId: metadata.BookId,
            Title: metadata.Title,
            Author: metadata.Author,
            Genre: metadata.Genre,
            BookType: metadata.BookType?.ToString().ToLowerInvariant(),
            SourcePath: sourcePath,
            SourceHash: string.Empty,
            SourceSizeBytes: 0,
            SourceCharacterCount: 0,
            TargetTokens: chunkingOptions.TargetTokens,
            OverlapTokens: chunkingOptions.OverlapTokens,
            ChunkerVersion: IngestionFingerprint.ChunkerVersion,
            EmbeddingModel: null,
            EmbeddingVersion: null,
            GenerationFingerprint: null,
            ExpectedChunkCount: 0,
            EmbeddedChunkCount: 0,
            Reconciliation: null,
            ExpectedChunks: []);
        var manifestPath = await manifestStore.SaveAsync(manifest, cancellationToken).ConfigureAwait(false);

        try
        {
            var document = await documentReader.ReadAsync(sourcePath, metadata, cancellationToken).ConfigureAwait(false);
            var chunks = chunker.Chunk(document, chunkingOptions, cancellationToken);
            if (chunks.Count == 0)
            {
                throw new InvalidDataException("The source document did not produce any non-empty chunks.");
            }

            var expectedChunks = chunks.Select(ToManifestEntry).ToArray();
            manifest = manifest with
            {
                SourcePath = document.SourcePath,
                SourceHash = document.SourceHash,
                SourceSizeBytes = document.SourceSizeBytes,
                SourceCharacterCount = document.SourceCharacterCount,
                ExpectedChunkCount = chunks.Count,
                ExpectedChunks = expectedChunks
            };
            manifestPath = await manifestStore.SaveAsync(manifest, cancellationToken).ConfigureAwait(false);

            if (dryRun)
            {
                stopwatch.Stop();
                return await CompleteAsync(
                    IngestStatus.DryRun,
                    IngestionRunStatus.DryRun,
                    generationId: null,
                    embeddedCount: 0,
                    reconciliation: null).ConfigureAwait(false);
            }

            var modelIdentity = await embeddingGenerator.GetModelIdentityAsync(cancellationToken).ConfigureAwait(false);
            var fingerprint = IngestionFingerprint.Create(document, chunkingOptions, modelIdentity);
            var generationId = fingerprint;
            manifest = manifest with
            {
                EmbeddingModel = modelIdentity.Model,
                EmbeddingVersion = modelIdentity.Version,
                GenerationFingerprint = fingerprint
            };
            manifestPath = await manifestStore.SaveAsync(manifest, cancellationToken).ConfigureAwait(false);

            var storedChunks = await chunkStore.GetBookChunksAsync(metadata.BookId, cancellationToken)
                .ConfigureAwait(false);
            var report = BookChunkReconciler.Compare(chunks, storedChunks, fingerprint, modelIdentity);
            manifest = manifest with { Reconciliation = report };

            if (reconcileOnly && !applyRepair)
            {
                stopwatch.Stop();
                var status = report.IsConsistent ? IngestStatus.Unchanged : IngestStatus.DriftDetected;
                var manifestStatus = report.IsConsistent
                    ? IngestionRunStatus.Unchanged
                    : IngestionRunStatus.DriftDetected;
                return await CompleteAsync(status, manifestStatus, generationId, 0, report).ConfigureAwait(false);
            }

            var activeFingerprint = await chunkStore
                .GetActiveGenerationFingerprintAsync(metadata.BookId, cancellationToken)
                .ConfigureAwait(false);

            if (report.IsConsistent && string.Equals(activeFingerprint, fingerprint, StringComparison.Ordinal))
            {
                await chunkStore.CommitGenerationAsync(metadata.BookId, generationId, cancellationToken)
                    .ConfigureAwait(false);
                stopwatch.Stop();
                logger.LogInformation(
                    "Book ingestion unchanged for {BookId}; {ChunkCount} chunks verified in Qdrant.",
                    metadata.BookId,
                    chunks.Count);
                return await CompleteAsync(
                    IngestStatus.Unchanged,
                    IngestionRunStatus.Unchanged,
                    generationId,
                    0,
                    report).ConfigureAwait(false);
            }

            var currentActive = storedChunks
                .Where(chunk =>
                    chunk.GenerationId.Equals(generationId, StringComparison.Ordinal) &&
                    chunk.GenerationFingerprint.Equals(fingerprint, StringComparison.Ordinal) &&
                    chunk.GenerationState.Equals("active", StringComparison.Ordinal))
                .GroupBy(static chunk => chunk.ChunkId, StringComparer.Ordinal)
                .Where(static group => group.Count() == 1)
                .ToDictionary(static group => group.Key, static group => group.Single(), StringComparer.Ordinal);

            var chunksToEmbed = string.Equals(activeFingerprint, fingerprint, StringComparison.Ordinal)
                ? chunks.Where(chunk =>
                    !currentActive.TryGetValue(chunk.ChunkId, out var stored) ||
                    !BookChunkReconciler.Matches(chunk, stored, modelIdentity)).ToArray()
                : chunks.ToArray();

            var stagingStarted = false;
            var commitAttempted = false;
            var embeddedCount = 0;
            try
            {
                for (var offset = 0; offset < chunksToEmbed.Length; offset += options.Value.UpsertBatchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var batchChunks = chunksToEmbed.Skip(offset).Take(options.Value.UpsertBatchSize).ToArray();
                    var embedded = new List<EmbeddedBookChunk>(batchChunks.Length);

                    foreach (var chunk in batchChunks)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var embedding = await embeddingGenerator.GenerateAsync(chunk.Text, cancellationToken)
                            .ConfigureAwait(false);
                        if (embedding.Vector.Length == 0)
                        {
                            throw new InvalidDataException($"The embedding model returned an empty vector for chunk {chunk.ChunkId}.");
                        }

                        if (!string.Equals(embedding.Model, modelIdentity.Model, StringComparison.Ordinal) ||
                            !string.Equals(embedding.Version, modelIdentity.Version, StringComparison.Ordinal))
                        {
                            throw new InvalidOperationException("The embedding model identity changed during ingestion.");
                        }

                        embedded.Add(new EmbeddedBookChunk(chunk, embedding));
                    }

                    stagingStarted = true;
                    await chunkStore.StageBatchAsync(
                        metadata.BookId,
                        generationId,
                        fingerprint,
                        embedded,
                        cancellationToken).ConfigureAwait(false);
                    embeddedCount += embedded.Count;

                    foreach (var chunk in batchChunks)
                    {
                        logger.LogDebug(
                            "Ingestion chunk staged: run {RunId}, book {BookId}, generation {GenerationId}, " +
                            "chunk {ChunkIndex} ({ChunkId}), source [{SourceStart}, {SourceEnd}), " +
                            "{CharacterCount} characters, hash {ContentHash}.",
                            runId,
                            metadata.BookId,
                            generationId,
                            chunk.ChunkIndex,
                            chunk.ChunkId,
                            chunk.SourceStart,
                            chunk.SourceEnd,
                            chunk.Text.Length,
                            chunk.ContentHash);
                    }

                    logger.LogInformation(
                        "Staged {BatchCount} chunks for {BookId}; {CompletedCount}/{TotalCount} embedded.",
                        embedded.Count,
                        metadata.BookId,
                        embeddedCount,
                        chunksToEmbed.Length);
                    manifest = manifest with { EmbeddedChunkCount = embeddedCount };
                    manifestPath = await manifestStore.SaveAsync(manifest, CancellationToken.None).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                commitAttempted = true;
                await chunkStore.CommitGenerationAsync(metadata.BookId, generationId, cancellationToken)
                    .ConfigureAwait(false);

                var expectedIds = chunks.Select(static chunk => chunk.ChunkId).ToArray();
                await chunkStore.DeleteUnexpectedPointsAsync(
                    metadata.BookId,
                    generationId,
                    expectedIds,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception operationException) when (stagingStarted && !commitAttempted)
            {
                try
                {
                    await chunkStore.AbandonGenerationAsync(metadata.BookId, generationId, CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch (Exception cleanupException)
                {
                    throw new AggregateException(
                        $"Ingestion failed and staged generation cleanup also failed for book '{metadata.BookId}'.",
                        operationException,
                        cleanupException);
                }

                throw;
            }

            var verifiedChunks = await chunkStore.GetBookChunksAsync(metadata.BookId, cancellationToken)
                .ConfigureAwait(false);
            var verifiedReport = BookChunkReconciler.Compare(chunks, verifiedChunks, fingerprint, modelIdentity);
            if (!verifiedReport.IsConsistent)
            {
                throw new InvalidOperationException(
                    $"Qdrant generation '{generationId}' did not reconcile after writing: " +
                    $"{verifiedReport.MissingChunkCount} missing, {verifiedReport.UnexpectedChunkCount} unexpected, " +
                    $"{verifiedReport.MismatchedChunkCount} mismatched, {verifiedReport.NonActiveChunkCount} non-active chunks.");
            }

            stopwatch.Stop();
            var completedStatus = reconcileOnly ? IngestStatus.Reconciled : IngestStatus.Ingested;
            var completedManifestStatus = reconcileOnly
                ? IngestionRunStatus.Reconciled
                : IngestionRunStatus.Ingested;
            logger.LogInformation(
                "Book ingestion completed for {BookId}; {ChunkCount} chunks committed as generation {GenerationId}.",
                metadata.BookId,
                chunks.Count,
                generationId);
            return await CompleteAsync(
                completedStatus,
                completedManifestStatus,
                generationId,
                embeddedCount,
                report).ConfigureAwait(false);
        }
        catch (Exception operationException)
        {
            var failedStatus = operationException is OperationCanceledException
                ? IngestionRunStatus.Cancelled
                : IngestionRunStatus.Failed;
            try
            {
                manifest = manifest with { Status = failedStatus, CompletedAtUtc = DateTimeOffset.UtcNow };
                await manifestStore.SaveAsync(manifest, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception manifestException)
            {
                throw new AggregateException(
                    $"The ingestion operation failed and its manifest could not be updated at '{manifestPath}'.",
                    operationException,
                    manifestException);
            }

            throw;
        }

        async Task<IngestBookResult> CompleteAsync(
            IngestStatus status,
            IngestionRunStatus manifestStatus,
            string? generationId,
            int embeddedCount,
            BookReconciliationReport? reconciliation)
        {
            manifest = manifest with
            {
                Status = manifestStatus,
                CompletedAtUtc = DateTimeOffset.UtcNow,
                GenerationFingerprint = generationId,
                EmbeddedChunkCount = embeddedCount,
                Reconciliation = reconciliation
            };
            manifestPath = await manifestStore.SaveAsync(manifest, CancellationToken.None).ConfigureAwait(false);
            return new IngestBookResult(
                status,
                manifest.ExpectedChunkCount,
                embeddedCount,
                generationId,
                stopwatch.Elapsed,
                manifest.SourceSizeBytes,
                manifest.SourceCharacterCount,
                manifestPath,
                manifest.ExpectedChunks,
                reconciliation);
        }
    }

    private static IngestionChunkManifestEntry ToManifestEntry(BookClubBuddy.Domain.Books.BookChunk chunk) =>
        new(
            chunk.ChunkId,
            chunk.ChunkIndex,
            chunk.SourceStart,
            chunk.SourceEnd,
            chunk.Text.Length,
            chunk.ContentHash,
            chunk.ChapterId,
            chunk.ChapterTitle,
            chunk.SectionTitle,
            chunk.PageStart,
            chunk.PageEnd);
}
