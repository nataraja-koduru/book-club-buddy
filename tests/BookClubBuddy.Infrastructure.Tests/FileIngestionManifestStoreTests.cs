using System.Text.Json;
using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Infrastructure.Ingestion;
using Microsoft.Extensions.Options;

namespace BookClubBuddy.Infrastructure.Tests;

[TestClass]
public sealed class FileIngestionManifestStoreTests
{
    [TestMethod]
    public async Task SaveAsync_AtomicallyUpdatesExpectedChunkManifestWithoutStoringText()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"bookclub-manifest-{Guid.NewGuid():N}");
        try
        {
            var store = new FileIngestionManifestStore(
                Options.Create(new IngestionManifestOptions { DirectoryPath = directory }));
            var runId = Guid.NewGuid();
            var manifest = new IngestionManifest(
                1,
                runId,
                DateTimeOffset.UtcNow,
                null,
                IngestionRunStatus.Started,
                "../unsafe-book-id",
                "Title",
                "Author",
                null,
                null,
                @"C:\Books\source.md",
                "source-hash",
                123,
                100,
                600,
                75,
                "structure-aware-v2-source-spans",
                null,
                null,
                null,
                1,
                0,
                null,
                [
                    new IngestionChunkManifestEntry(
                        "book:000000",
                        0,
                        12,
                        28,
                        16,
                        "chunk-hash",
                        "chapter-1",
                        "Chapter 1",
                        null,
                        null,
                        null)
                ]);

            var initialPath = await store.SaveAsync(manifest, CancellationToken.None);
            var finalPath = await store.SaveAsync(
                manifest with
                {
                    Status = IngestionRunStatus.DryRun,
                    CompletedAtUtc = DateTimeOffset.UtcNow
                },
                CancellationToken.None);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(finalPath));

            Assert.AreEqual(initialPath, finalPath);
            Assert.IsTrue(File.Exists(finalPath));
            Assert.AreEqual("dryRun", json.RootElement.GetProperty("status").GetString());
            Assert.AreEqual(28, json.RootElement.GetProperty("expectedChunks")[0].GetProperty("sourceEnd").GetInt32());
            Assert.IsFalse(json.RootElement.ToString().Contains("book text", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
