namespace BookClubBuddy.Application.Ingestion;

public enum IngestStatus
{
    DryRun,
    DriftDetected,
    Unchanged,
    Reconciled,
    Ingested
}

public sealed record IngestBookResult(
    IngestStatus Status,
    int ChunkCount,
    int EmbeddedCount,
    string? GenerationId,
    TimeSpan Elapsed,
    long SourceSizeBytes = 0,
    int SourceCharacterCount = 0,
    string? ManifestPath = null,
    IReadOnlyList<IngestionChunkManifestEntry>? Chunks = null,
    BookReconciliationReport? Reconciliation = null);
