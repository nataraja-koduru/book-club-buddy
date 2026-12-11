using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.Application.Ingestion;

public interface IChunker
{
    IReadOnlyList<BookChunk> Chunk(
        BookDocument document,
        ChunkingOptions options,
        CancellationToken cancellationToken);
}
