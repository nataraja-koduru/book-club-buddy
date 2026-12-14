namespace BookClubBuddy.Domain.Books;

public sealed record DocumentSection(
    string Text,
    string? ChapterId = null,
    string? ChapterTitle = null,
    string? SectionTitle = null,
    int? PageStart = null,
    int? PageEnd = null,
    IReadOnlyList<SourceCharacterSpan>? SourceSpans = null);
