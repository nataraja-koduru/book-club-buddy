namespace BookClubBuddy.RAG.Ingestion;

public sealed class BookIngestionOptions
{
    public const string SectionName = "Ingestion";

    public int TargetTokens { get; set; } = 600;

    public int OverlapTokens { get; set; } = 75;

    public int UpsertBatchSize { get; set; } = 16;
}
