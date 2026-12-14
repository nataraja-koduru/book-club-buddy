namespace BookClubBuddy.Application.Ingestion;

public interface IBookChunkStore
{
    Task<IReadOnlyList<StoredBookChunk>> GetBookChunksAsync(
        string bookId,
        CancellationToken cancellationToken);

    Task<string?> GetActiveGenerationFingerprintAsync(
        string bookId,
        CancellationToken cancellationToken);

    Task DeleteUnexpectedPointsAsync(
        string bookId,
        string generationId,
        IReadOnlyList<string> expectedChunkIds,
        CancellationToken cancellationToken);

    Task StageBatchAsync(
        string bookId,
        string generationId,
        string generationFingerprint,
        IReadOnlyList<EmbeddedBookChunk> batch,
        CancellationToken cancellationToken);

    Task CommitGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken);

    Task AbandonGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken);
}
