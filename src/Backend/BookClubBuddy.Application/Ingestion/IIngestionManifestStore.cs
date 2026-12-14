namespace BookClubBuddy.Application.Ingestion;

public interface IIngestionManifestStore
{
    Task<string> SaveAsync(
        IngestionManifest manifest,
        CancellationToken cancellationToken);
}
