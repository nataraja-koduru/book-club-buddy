namespace BookClubBuddy.Domain.Books;

public sealed record BookChunk(
    BookMetadata Book,
    string ChunkId,
    int ChunkIndex,
    string Text,
    string ContentHash,
    string? ChapterId,
    string? ChapterTitle,
    string? SectionTitle,
    int? PageStart,
    int? PageEnd,
    int? SourceStart = null,
    int? SourceEnd = null);
