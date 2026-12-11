namespace BookClubBuddy.Application.Ingestion;

public enum IngestStatus
{
    DryRun,
    Unchanged,
    Ingested
}

public sealed record IngestBookResult(
    IngestStatus Status,
    int ChunkCount,
    int EmbeddedCount,
    string? GenerationId,
    TimeSpan Elapsed);
