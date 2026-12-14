using System.Security.Cryptography;
using System.Text;
using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;

namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed class QdrantBookChunkStore(
    QdrantClient client,
    IOptions<QdrantOptions> options) : IBookChunkStore
{
    private const string BookIdField = "book_id";
    private const string GenerationIdField = "generation_id";
    private const string GenerationStateField = "generation_state";
    private const string ActiveState = "active";
    private const string StagedState = "staged";

    public async Task<IReadOnlyList<StoredBookChunk>> GetBookChunksAsync(
        string bookId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookId);
        var collectionName = options.Value.CollectionName;
        if (!await client.CollectionExistsAsync(collectionName, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        var chunks = new List<StoredBookChunk>();
        PointId? offset = null;
        do
        {
            var response = await client.ScrollAsync(
                collectionName,
                filter: new Filter { Must = { KeywordEquals(BookIdField, bookId) } },
                limit: 256,
                offset: offset,
                payloadSelector: true,
                cancellationToken: cancellationToken).ConfigureAwait(false);

            chunks.AddRange(response.Result.Select(ParseStoredChunk));
            offset = response.NextPageOffset.PointIdOptionsCase == PointId.PointIdOptionsOneofCase.None
                ? null
                : response.NextPageOffset;
        }
        while (offset is not null);

        return chunks;
    }

    public async Task<string?> GetActiveGenerationFingerprintAsync(
        string bookId,
        CancellationToken cancellationToken)
    {
        if (!await client.CollectionExistsAsync(options.Value.CollectionName, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var points = await client.ScrollAsync(
            options.Value.CollectionName,
            filter: new Filter
            {
                Must =
                {
                    KeywordEquals(BookIdField, bookId),
                    KeywordEquals(GenerationStateField, ActiveState)
                }
            },
            limit: 1,
            payloadSelector: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var point = points.Result.FirstOrDefault();
        return point is not null &&
               point.Payload.TryGetValue("generation_fingerprint", out var fingerprint)
            ? fingerprint.StringValue
            : null;
    }

    public async Task DeleteUnexpectedPointsAsync(
        string bookId,
        string generationId,
        IReadOnlyList<string> expectedChunkIds,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookId);
        ArgumentException.ThrowIfNullOrWhiteSpace(generationId);
        ArgumentNullException.ThrowIfNull(expectedChunkIds);

        var expectedIds = expectedChunkIds.ToHashSet(StringComparer.Ordinal);
        var points = await GetBookChunksAsync(bookId, cancellationToken).ConfigureAwait(false);
        var unexpectedIds = points
            .Where(chunk =>
                chunk.GenerationId.Equals(generationId, StringComparison.Ordinal) &&
                (!expectedIds.Contains(chunk.ChunkId) ||
                 chunk.PointId != CreatePointId(bookId, generationId, chunk.ChunkId)))
            .Select(static chunk => chunk.PointId)
            .Distinct()
            .ToArray();
        if (unexpectedIds.Length == 0)
        {
            return;
        }

        await client.DeleteAsync(
            options.Value.CollectionName,
            unexpectedIds,
            wait: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task StageBatchAsync(
        string bookId,
        string generationId,
        string generationFingerprint,
        IReadOnlyList<EmbeddedBookChunk> batch,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookId);
        ArgumentException.ThrowIfNullOrWhiteSpace(generationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(generationFingerprint);
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.Count == 0)
        {
            return;
        }

        var vectorSize = batch[0].Embedding.Vector.Length;
        if (vectorSize == 0 ||
            batch.Any(item => item.Embedding.Vector.Length != vectorSize))
        {
            throw new InvalidOperationException("All Qdrant points in a batch must have the same non-empty vector dimension.");
        }

        await EnsureCollectionAsync((ulong)vectorSize, cancellationToken).ConfigureAwait(false);

        var points = batch.Select(item => CreatePoint(bookId, generationId, generationFingerprint, item)).ToArray();
        await client.UpsertAsync(
            options.Value.CollectionName,
            points,
            wait: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task CommitGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken)
    {
        var generationFilter = new Filter
        {
            Must =
            {
                KeywordEquals(BookIdField, bookId),
                KeywordEquals(GenerationIdField, generationId)
            }
        };

        await client.SetPayloadAsync(
            options.Value.CollectionName,
            new Dictionary<string, Value>
            {
                [GenerationStateField] = "active",
                ["committed_at"] = DateTimeOffset.UtcNow.ToString("O")
            },
            filter: generationFilter,
            wait: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var supersededGenerations = new Filter
        {
            Must = { KeywordEquals(BookIdField, bookId) },
            MustNot = { KeywordEquals(GenerationIdField, generationId) }
        };

        await client.DeleteAsync(
            options.Value.CollectionName,
            supersededGenerations,
            wait: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task AbandonGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken)
    {
        var stagedGeneration = new Filter
        {
            Must =
            {
                KeywordEquals(BookIdField, bookId),
                KeywordEquals(GenerationIdField, generationId),
                KeywordEquals(GenerationStateField, StagedState)
            }
        };

        await client.DeleteAsync(
            options.Value.CollectionName,
            stagedGeneration,
            wait: true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private async Task EnsureCollectionAsync(ulong vectorSize, CancellationToken cancellationToken)
    {
        var collectionName = options.Value.CollectionName;
        if (!await client.CollectionExistsAsync(collectionName, cancellationToken).ConfigureAwait(false))
        {
            await client.CreateCollectionAsync(
                collectionName,
                new VectorParams { Size = vectorSize, Distance = Distance.Cosine },
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return;
        }

        var collection = await client.GetCollectionInfoAsync(collectionName, cancellationToken).ConfigureAwait(false);
        var existingSize = collection.Config.Params.VectorsConfig.Params.Size;
        if (existingSize != vectorSize)
        {
            throw new InvalidOperationException(
                $"Qdrant collection '{collectionName}' uses {existingSize}-dimensional vectors, but the configured embedding model returned {vectorSize}. Use a compatible collection or re-create it after backing up its data.");
        }
    }

    private static PointStruct CreatePoint(
        string bookId,
        string generationId,
        string generationFingerprint,
        EmbeddedBookChunk embedded)
    {
        var chunk = embedded.Chunk;
        var point = new PointStruct
        {
            Id = CreatePointId(bookId, generationId, chunk.ChunkId),
            Vectors = embedded.Embedding.Vector,
            Payload =
            {
                [BookIdField] = bookId,
                ["title"] = chunk.Book.Title,
                ["author"] = chunk.Book.Author,
                ["chunk_id"] = chunk.ChunkId,
                ["chunk_index"] = chunk.ChunkIndex,
                ["text"] = chunk.Text,
                ["content_hash"] = chunk.ContentHash,
                ["embedding_model"] = embedded.Embedding.Model,
                ["embedding_version"] = embedded.Embedding.Version,
                [GenerationIdField] = generationId,
                ["generation_fingerprint"] = generationFingerprint,
                [GenerationStateField] = StagedState
            }
        };

        AddOptionalPayload(point.Payload, "genre", chunk.Book.Genre);
        AddOptionalPayload(point.Payload, "book_type", chunk.Book.BookType?.ToString().ToLowerInvariant());
        AddOptionalPayload(point.Payload, "chapter_id", chunk.ChapterId);
        AddOptionalPayload(point.Payload, "chapter_title", chunk.ChapterTitle);
        AddOptionalPayload(point.Payload, "section_title", chunk.SectionTitle);
        AddOptionalPayload(point.Payload, "page_start", chunk.PageStart);
        AddOptionalPayload(point.Payload, "page_end", chunk.PageEnd);
        AddOptionalPayload(point.Payload, "source_start", chunk.SourceStart);
        AddOptionalPayload(point.Payload, "source_end", chunk.SourceEnd);
        point.Payload["character_count"] = chunk.Text.Length;
        return point;
    }

    private static StoredBookChunk ParseStoredChunk(RetrievedPoint point)
    {
        if (!point.Id.HasUuid || !Guid.TryParse(point.Id.Uuid, out var pointId))
        {
            throw new InvalidDataException("A book chunk in Qdrant has an unsupported point ID; expected a UUID.");
        }

        var payload = point.Payload;
        return new StoredBookChunk(
            pointId,
            GetString(payload, "title"),
            GetString(payload, "author"),
            GetOptionalString(payload, "genre"),
            GetOptionalString(payload, "book_type"),
            GetString(payload, "chunk_id"),
            GetInt32(payload, "chunk_index") ?? -1,
            GetString(payload, "content_hash"),
            GetInt32(payload, "source_start"),
            GetInt32(payload, "source_end"),
            GetInt32(payload, "character_count"),
            GetOptionalString(payload, "chapter_id"),
            GetOptionalString(payload, "chapter_title"),
            GetOptionalString(payload, "section_title"),
            GetInt32(payload, "page_start"),
            GetInt32(payload, "page_end"),
            GetString(payload, GenerationIdField),
            GetString(payload, "generation_fingerprint"),
            GetString(payload, GenerationStateField),
            GetString(payload, "embedding_model"),
            GetString(payload, "embedding_version"));
    }

    private static string GetString(IDictionary<string, Value> payload, string key) =>
        payload.TryGetValue(key, out var value) ? value.StringValue : string.Empty;

    private static string? GetOptionalString(IDictionary<string, Value> payload, string key) =>
        payload.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value.StringValue)
            ? value.StringValue
            : null;

    private static int? GetInt32(IDictionary<string, Value> payload, string key)
    {
        if (!payload.TryGetValue(key, out var value) ||
            value.KindCase != Value.KindOneofCase.IntegerValue ||
            value.IntegerValue is < int.MinValue or > int.MaxValue)
        {
            return null;
        }

        return (int)value.IntegerValue;
    }

    private static void AddOptionalPayload(IDictionary<string, Value> payload, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            payload[key] = value;
        }
    }

    private static void AddOptionalPayload(IDictionary<string, Value> payload, string key, int? value)
    {
        if (value.HasValue)
        {
            payload[key] = value.Value;
        }
    }

    private static Condition KeywordEquals(string key, string value) =>
        new()
        {
            Field = new FieldCondition
            {
                Key = key,
                Match = new Match { Keyword = value }
            }
        };

    private static Guid CreatePointId(string bookId, string generationId, string chunkId)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{bookId}\n{generationId}\n{chunkId}"));
        return new Guid(bytes.AsSpan(0, 16));
    }
}
