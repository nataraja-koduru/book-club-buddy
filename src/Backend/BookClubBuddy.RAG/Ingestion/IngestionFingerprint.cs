using System.Security.Cryptography;
using System.Text;
using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.RAG.Ingestion;

public static class IngestionFingerprint
{
    public const string ChunkerVersion = "structure-aware-v2-source-spans";

    public static string Create(
        BookDocument document,
        ChunkingOptions chunkingOptions,
        EmbeddingModelIdentity embeddingModel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(chunkingOptions);
        ArgumentNullException.ThrowIfNull(embeddingModel);

        var canonical = string.Join(
            '\n',
            document.SourceHash,
            document.Metadata.BookId,
            document.Metadata.Title,
            document.Metadata.Author,
            document.Metadata.Genre ?? string.Empty,
            document.Metadata.BookType?.ToString() ?? string.Empty,
            ChunkerVersion,
            chunkingOptions.TargetTokens,
            chunkingOptions.OverlapTokens,
            embeddingModel.Model,
            embeddingModel.Version);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
