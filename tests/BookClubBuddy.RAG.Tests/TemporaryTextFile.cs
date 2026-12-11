namespace BookClubBuddy.RAG.Tests;

internal sealed class TemporaryTextFile : IDisposable
{
    public TemporaryTextFile(string extension, string contents)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid():N}{extension}");
        File.WriteAllText(Path, contents);
    }

    public string Path { get; }

    public void Dispose()
    {
        File.Delete(Path);
    }
}
