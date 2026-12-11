using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.Application.Ingestion;

public interface IBookDocumentReader
{
    Task<BookDocument> ReadAsync(
        string path,
        BookMetadata metadata,
        CancellationToken cancellationToken);
}
