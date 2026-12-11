namespace BookClubBuddy.Application.Ingestion;

public sealed record EmbeddingModelIdentity(
    string Model,
    string Version);
