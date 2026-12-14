using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.Application.Ingestion;

public interface IReconcileBook
{
    Task<IngestBookResult> ExecuteAsync(
        ReconcileBookRequest request,
        CancellationToken cancellationToken);
}

public sealed record ReconcileBookRequest(
    string SourcePath,
    BookMetadata Metadata,
    bool Apply,
    bool Verbose = false);
