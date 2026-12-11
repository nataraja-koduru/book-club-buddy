using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;
using BookClubBuddy.Infrastructure.Ingestion;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using Testcontainers.Qdrant;

namespace BookClubBuddy.Infrastructure.Tests;

[TestClass]
public sealed class QdrantBookChunkStoreTests
{
    [TestMethod]
    [TestCategory("Integration")]
    public async Task CommitReplacesPriorGenerationAndAbandonKeepsCommittedPoints()
    {
        await using var container = new QdrantBuilder("qdrant/qdrant:v1.20.3").Build();
        await container.StartAsync();

        using var client = new QdrantClient(new Uri(container.GetGrpcConnectionString()));
        var collectionName = $"book_chunks_test_{Guid.NewGuid():N}";
        var store = new QdrantBookChunkStore(
            client,
            Options.Create(new QdrantOptions
            {
                Endpoint = new Uri(container.GetGrpcConnectionString()),
                CollectionName = collectionName
            }));

        await store.StageBatchAsync("book-1", "generation-1", "fingerprint-1", [EmbeddedChunk(0)], CancellationToken.None);
        await store.CommitGenerationAsync("book-1", "generation-1", CancellationToken.None);

        await store.StageBatchAsync(
            "book-1",
            "generation-2",
            "fingerprint-2",
            [EmbeddedChunk(0), EmbeddedChunk(1)],
            CancellationToken.None);
        await store.CommitGenerationAsync("book-1", "generation-2", CancellationToken.None);

        Assert.AreEqual(
            "fingerprint-2",
            await store.GetActiveGenerationFingerprintAsync("book-1", CancellationToken.None));

        await store.StageBatchAsync("book-1", "generation-3", "fingerprint-3", [EmbeddedChunk(0)], CancellationToken.None);
        await store.AbandonGenerationAsync("book-1", "generation-3", CancellationToken.None);

        var points = await client.ScrollAsync(
            collectionName,
            filter: new Filter
            {
                Must =
                {
                    new Condition
                    {
                        Field = new FieldCondition
                        {
                            Key = "book_id",
                            Match = new Match { Keyword = "book-1" }
                        }
                    }
                }
            },
            limit: 10,
            payloadSelector: new WithPayloadSelector { Enable = true },
            cancellationToken: CancellationToken.None);

        Assert.AreEqual(2, points.Result.Count);
        Assert.AreEqual(
            "fingerprint-2",
            points.Result[0].Payload["generation_fingerprint"].StringValue);
    }

    private static EmbeddedBookChunk EmbeddedChunk(int index)
    {
        var book = new BookMetadata("book-1", "Title", "Author", "History", BookType.Nonfiction);
        var chunk = new BookChunk(
            book,
            $"{book.BookId}:{index:D6}",
            index,
            $"Chunk {index} text.",
            $"hash-{index}",
            "chapter-1",
            "Chapter 1",
            null,
            null,
            null);
        return new EmbeddedBookChunk(chunk, new GeneratedEmbedding([0.1f, 0.2f, 0.3f], "test-model", "test-version"));
    }
}
