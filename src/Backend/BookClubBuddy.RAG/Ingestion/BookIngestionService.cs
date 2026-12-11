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
    IOptions<BookIngestionOptions> options,
    ILogger<BookIngestionService> logger) : IIngestBook
{
    public async Task<IngestBookResult> ExecuteAsync(
        IngestBookRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Metadata);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SourcePath);

        var stopwatch = Stopwatch.StartNew();
        var document = await documentReader.ReadAsync(
            request.SourcePath,
            request.Metadata,
            cancellationToken).ConfigureAwait(false);
        var chunkingOptions = new ChunkingOptions(options.Value.TargetTokens, options.Value.OverlapTokens);
        var chunks = chunker.Chunk(document, chunkingOptions, cancellationToken);
        if (chunks.Count == 0)
        {
            throw new InvalidDataException("The source document did not produce any non-empty chunks.");
        }

        if (request.DryRun)
        {
            stopwatch.Stop();
            return new IngestBookResult(IngestStatus.DryRun, chunks.Count, 0, null, stopwatch.Elapsed);
        }

        var modelIdentity = await embeddingGenerator.GetModelIdentityAsync(cancellationToken).ConfigureAwait(false);
        var fingerprint = IngestionFingerprint.Create(document, chunkingOptions, modelIdentity);
        var generationId = fingerprint;
        var activeFingerprint = await chunkStore
            .GetActiveGenerationFingerprintAsync(request.Metadata.BookId, cancellationToken)
            .ConfigureAwait(false);

        if (string.Equals(activeFingerprint, fingerprint, StringComparison.Ordinal))
        {
            await chunkStore
                .CommitGenerationAsync(request.Metadata.BookId, generationId, cancellationToken)
                .ConfigureAwait(false);

            stopwatch.Stop();
            logger.LogInformation(
                "Book ingestion unchanged for {BookId}; {ChunkCount} chunks already indexed.",
                request.Metadata.BookId,
                chunks.Count);
            return new IngestBookResult(IngestStatus.Unchanged, chunks.Count, 0, generationId, stopwatch.Elapsed);
        }

        var stagingStarted = false;
        var commitAttempted = false;
        var committed = false;
        var embeddedCount = 0;
        try
        {
            for (var offset = 0; offset < chunks.Count; offset += options.Value.UpsertBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var embedded = new List<EmbeddedBookChunk>(
                    Math.Min(options.Value.UpsertBatchSize, chunks.Count - offset));

                foreach (var chunk in chunks.Skip(offset).Take(options.Value.UpsertBatchSize))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var embedding = await embeddingGenerator
                        .GenerateAsync(chunk.Text, cancellationToken)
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
                    request.Metadata.BookId,
                    generationId,
                    fingerprint,
                    embedded,
                    cancellationToken).ConfigureAwait(false);
                embeddedCount += embedded.Count;
                logger.LogInformation(
                    "Staged {BatchCount} chunks for {BookId}; {CompletedCount}/{TotalCount} embedded.",
                    embedded.Count,
                    request.Metadata.BookId,
                    embeddedCount,
                    chunks.Count);
            }

            commitAttempted = true;
            await chunkStore
                .CommitGenerationAsync(request.Metadata.BookId, generationId, cancellationToken)
                .ConfigureAwait(false);
            committed = true;
        }
        catch (Exception operationException) when (stagingStarted && !commitAttempted)
        {
            try
            {
                await chunkStore
                    .AbandonGenerationAsync(request.Metadata.BookId, generationId, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException(
                    $"Ingestion failed and staged generation cleanup also failed for book '{request.Metadata.BookId}'.",
                    operationException,
                    cleanupException);
            }

            throw;
        }

        if (!committed)
        {
            throw new InvalidOperationException("The ingestion generation did not reach a committed state.");
        }

        stopwatch.Stop();
        logger.LogInformation(
            "Book ingestion completed for {BookId}; {ChunkCount} chunks committed as generation {GenerationId}.",
            request.Metadata.BookId,
            chunks.Count,
            generationId);
        return new IngestBookResult(IngestStatus.Ingested, chunks.Count, embeddedCount, generationId, stopwatch.Elapsed);
    }
}
