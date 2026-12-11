namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    public Uri BaseUrl { get; set; } = new("http://localhost:11434");

    public string EmbeddingModel { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 120;
}
