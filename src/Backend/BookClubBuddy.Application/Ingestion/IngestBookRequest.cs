using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.Application.Ingestion;

public sealed record IngestBookRequest(
    string SourcePath,
    BookMetadata Metadata,
    bool DryRun = false,
    bool Verbose = false);
