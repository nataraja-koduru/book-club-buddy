namespace BookClubBuddy.Domain.Books;

public sealed record BookDocument(
    BookMetadata Metadata,
    string SourcePath,
    string SourceHash,
    IReadOnlyList<DocumentSection> Sections,
    long SourceSizeBytes = 0,
    int SourceCharacterCount = 0);
