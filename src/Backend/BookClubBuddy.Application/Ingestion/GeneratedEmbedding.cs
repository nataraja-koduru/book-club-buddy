namespace BookClubBuddy.Application.Ingestion;

public sealed record GeneratedEmbedding(
    float[] Vector,
    string Model,
    string Version);
