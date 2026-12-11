namespace BookClubBuddy.Application.Ingestion;

public interface IEmbeddingGenerator
{
    Task<EmbeddingModelIdentity> GetModelIdentityAsync(
        CancellationToken cancellationToken);

    Task<GeneratedEmbedding> GenerateAsync(
        string text,
        CancellationToken cancellationToken);
}
