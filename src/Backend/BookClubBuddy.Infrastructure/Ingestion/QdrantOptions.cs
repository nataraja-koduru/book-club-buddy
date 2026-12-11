namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed class QdrantOptions
{
    public const string SectionName = "Qdrant";

    public Uri Endpoint { get; set; } = new("http://localhost:6334");

    public string CollectionName { get; set; } = "book_chunks";
}
