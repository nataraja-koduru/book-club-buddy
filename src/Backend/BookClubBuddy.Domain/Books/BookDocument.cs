namespace BookClubBuddy.Domain.Books;

public sealed record BookDocument(
    BookMetadata Metadata,
    string SourcePath,
    string SourceHash,
    IReadOnlyList<DocumentSection> Sections);
