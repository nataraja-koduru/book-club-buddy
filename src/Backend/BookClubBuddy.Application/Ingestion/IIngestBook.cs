namespace BookClubBuddy.Application.Ingestion;

public interface IIngestBook
{
    Task<IngestBookResult> ExecuteAsync(
        IngestBookRequest request,
        CancellationToken cancellationToken);
}
