using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using BookClubBuddy.Application.Ingestion;
using Microsoft.Extensions.Options;

namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed partial class FileIngestionManifestStore(
    IOptions<IngestionManifestOptions> options) : IIngestionManifestStore
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public async Task<string> SaveAsync(
        IngestionManifest manifest,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifest.BookId);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Value.DirectoryPath);

        var bookDirectory = Path.Combine(
            Path.GetFullPath(options.Value.DirectoryPath),
            $"{SafeBookDirectoryName(manifest.BookId)}-{BookIdHash(manifest.BookId)}");
        Directory.CreateDirectory(bookDirectory);

        var path = Path.Combine(bookDirectory, $"{manifest.RunId:N}.json");
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, manifest, SerializerOptions, cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporaryPath, path, overwrite: true);
            return path;
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var result = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };
        result.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return result;
    }

    private static string SafeBookDirectoryName(string bookId)
    {
        var safe = InvalidFileNameCharactersRegex().Replace(bookId, "-").Trim('.', '-', ' ');
        return safe.Length == 0 ? "book" : safe;
    }

    private static string BookIdHash(string bookId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(bookId)))[..12];

    [GeneratedRegex(@"[<>:""/\\|?*\x00-\x1f]+", RegexOptions.CultureInvariant)]
    private static partial Regex InvalidFileNameCharactersRegex();
}
