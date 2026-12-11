namespace BookClubBuddy.Domain.Books;

public sealed record BookMetadata(
    string BookId,
    string Title,
    string Author,
    string? Genre,
    BookType? BookType);
