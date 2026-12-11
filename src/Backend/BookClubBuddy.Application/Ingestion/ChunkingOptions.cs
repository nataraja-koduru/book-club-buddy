namespace BookClubBuddy.Application.Ingestion;

public sealed record ChunkingOptions(
    int TargetTokens,
    int OverlapTokens);
