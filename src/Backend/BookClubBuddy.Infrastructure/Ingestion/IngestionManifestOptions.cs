namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed class IngestionManifestOptions
{
    public const string SectionName = "Ingestion";

    public string DirectoryPath { get; set; } = ".bookclubbuddy/manifests";
}
