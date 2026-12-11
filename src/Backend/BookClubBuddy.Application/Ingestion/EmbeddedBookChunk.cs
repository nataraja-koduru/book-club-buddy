using BookClubBuddy.Domain.Books;

namespace BookClubBuddy.Application.Ingestion;

public sealed record EmbeddedBookChunk(
    BookChunk Chunk,
    GeneratedEmbedding Embedding);
