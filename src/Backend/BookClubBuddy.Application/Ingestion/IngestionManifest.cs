namespace BookClubBuddy.Application.Ingestion;

public enum IngestionRunStatus
{
    Started,
    DryRun,
    Unchanged,
    DriftDetected,
    Reconciled,
    Ingested,
    Failed,
    Cancelled
}

public sealed record IngestionChunkManifestEntry(
    string ChunkId,
    int ChunkIndex,
    int? SourceStart,
    int? SourceEnd,
    int CharacterCount,
    string ContentHash,
    string? ChapterId,
    string? ChapterTitle,
    string? SectionTitle,
    int? PageStart,
    int? PageEnd);

public sealed record BookChunkDifference(
    string Kind,
    string ChunkId,
    string Detail);

public sealed record BookReconciliationReport(
    int ExpectedChunkCount,
    int ActualActiveChunkCount,
    int MissingChunkCount,
    int UnexpectedChunkCount,
    int MismatchedChunkCount,
    int NonActiveChunkCount,
    IReadOnlyList<BookChunkDifference> Differences)
{
    public bool IsConsistent =>
        MissingChunkCount == 0 &&
        UnexpectedChunkCount == 0 &&
        MismatchedChunkCount == 0 &&
        NonActiveChunkCount == 0;
}

public sealed record StoredBookChunk(
    Guid PointId,
    string Title,
    string Author,
    string? Genre,
    string? BookType,
    string ChunkId,
    int ChunkIndex,
    string ContentHash,
    int? SourceStart,
    int? SourceEnd,
    int? CharacterCount,
    string? ChapterId,
    string? ChapterTitle,
    string? SectionTitle,
    int? PageStart,
    int? PageEnd,
    string GenerationId,
    string GenerationFingerprint,
    string GenerationState,
    string EmbeddingModel,
    string EmbeddingVersion);

public sealed record IngestionManifest(
    int SchemaVersion,
    Guid RunId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    IngestionRunStatus Status,
    string BookId,
    string Title,
    string Author,
    string? Genre,
    string? BookType,
    string SourcePath,
    string SourceHash,
    long SourceSizeBytes,
    int SourceCharacterCount,
    int TargetTokens,
    int OverlapTokens,
    string ChunkerVersion,
    string? EmbeddingModel,
    string? EmbeddingVersion,
    string? GenerationFingerprint,
    int ExpectedChunkCount,
    int EmbeddedChunkCount,
    BookReconciliationReport? Reconciliation,
    IReadOnlyList<IngestionChunkManifestEntry> ExpectedChunks);
