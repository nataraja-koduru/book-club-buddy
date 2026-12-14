using BookClubBuddy.Application.Ingestion;
using BookClubBuddy.Infrastructure.Ingestion;
using BookClubBuddy.RAG.Ingestion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.CommandLine;

namespace BookClubBuddy.Ingestion.Console;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var cancellationSource = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellationSource.Cancel();
        };
        System.Console.CancelKeyPress += cancelHandler;

        try
        {
            var root = new RootCommand("Ingest and reconcile local TXT and Markdown books with Qdrant.");
            root.Subcommands.Add(new IngestCommand().Create(RunIngestionAsync));
            root.Subcommands.Add(new ReconcileCommand().Create(RunReconciliationAsync));
            return await root.Parse(args)
                .InvokeAsync(cancellationToken: cancellationSource.Token)
                .ConfigureAwait(false);
        }
        finally
        {
            System.Console.CancelKeyPress -= cancelHandler;
        }
    }

    private static async Task<int> RunIngestionAsync(
        IngestBookRequest request,
        CancellationToken cancellationToken) =>
        await RunWithHostAsync(
            request.Verbose,
            async (services, token) =>
            {
                var result = await services.GetRequiredService<IIngestBook>()
                    .ExecuteAsync(request, token).ConfigureAwait(false);
                PrintResult(result, request.DryRun);
                return 0;
            },
            cancellationToken).ConfigureAwait(false);

    private static async Task<int> RunReconciliationAsync(
        ReconcileBookRequest request,
        CancellationToken cancellationToken) =>
        await RunWithHostAsync(
            request.Verbose,
            async (services, token) =>
            {
                var result = await services.GetRequiredService<IReconcileBook>()
                    .ExecuteAsync(request, token).ConfigureAwait(false);
                PrintResult(result, printChunks: false);
                return result.Status == IngestStatus.DriftDetected ? 3 : 0;
            },
            cancellationToken).ConfigureAwait(false);

    private static async Task<int> RunWithHostAsync(
        bool verbose,
        Func<IServiceProvider, CancellationToken, Task<int>> execute,
        CancellationToken cancellationToken)
    {
        IHost? host = null;
        try
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = [],
                ContentRootPath = AppContext.BaseDirectory
            });

            builder.Services
                .AddOptions<BookIngestionOptions>()
                .Bind(builder.Configuration.GetSection(BookIngestionOptions.SectionName))
                .Validate(options => options.TargetTokens > 0, "Ingestion:TargetTokens must be positive.")
                .Validate(options => options.OverlapTokens >= 0 && options.OverlapTokens < options.TargetTokens,
                    "Ingestion:OverlapTokens must be non-negative and smaller than TargetTokens.")
                .Validate(options => options.UpsertBatchSize > 0, "Ingestion:UpsertBatchSize must be positive.")
                .ValidateOnStart();

            builder.Logging.AddFilter(
                "BookClubBuddy.RAG.Ingestion.BookIngestionService",
                verbose ? LogLevel.Debug : LogLevel.Information);

            builder.Services.AddSingleton<TextNormalizer>();
            builder.Services.AddSingleton<IBookDocumentReader, TextBookDocumentReader>();
            builder.Services.AddSingleton<IChunker, StructureAwareChunker>();
            builder.Services.AddSingleton<BookIngestionService>();
            builder.Services.AddSingleton<IIngestBook>(services => services.GetRequiredService<BookIngestionService>());
            builder.Services.AddSingleton<IReconcileBook>(services => services.GetRequiredService<BookIngestionService>());
            builder.Services.AddLocalIngestionInfrastructure(builder.Configuration);

            host = builder.Build();
            await host.StartAsync(cancellationToken).ConfigureAwait(false);
            return await execute(host.Services, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            System.Console.Error.WriteLine("Ingestion cancelled.");
            return 130;
        }
        catch (Exception exception)
        {
            if (host is not null)
            {
                host.Services
                    .GetService<ILoggerFactory>()?
                    .CreateLogger("BookClubBuddy.Ingestion.Console")
                    .LogError(exception, "Book ingestion failed.");
            }

            System.Console.Error.WriteLine($"Ingestion failed: {exception.Message}");
            return 1;
        }
        finally
        {
            if (host is not null)
            {
                await host.StopAsync(CancellationToken.None).ConfigureAwait(false);
                host.Dispose();
            }
        }
    }

    private static void PrintResult(IngestBookResult result, bool printChunks)
    {
        System.Console.WriteLine(
            $"{result.Status}: {result.ChunkCount} chunks, {result.EmbeddedCount} embedded, " +
            $"generation {result.GenerationId ?? "preview"}, {result.Elapsed.TotalSeconds:F1}s.");
        System.Console.WriteLine(
            $"Source: {result.SourceSizeBytes:N0} bytes, {result.SourceCharacterCount:N0} characters.");
        if (!string.IsNullOrWhiteSpace(result.ManifestPath))
        {
            System.Console.WriteLine($"Manifest: {result.ManifestPath}");
        }

        if (result.Reconciliation is { } report)
        {
            var description = result.Status == IngestStatus.Reconciled ? "Before repair" : "Qdrant comparison";
            System.Console.WriteLine(
                $"{description}: expected {report.ExpectedChunkCount}, active {report.ActualActiveChunkCount}, " +
                $"missing {report.MissingChunkCount}, unexpected {report.UnexpectedChunkCount}, " +
                $"mismatched {report.MismatchedChunkCount}, non-active {report.NonActiveChunkCount}.");
            foreach (var difference in report.Differences.Take(100))
            {
                System.Console.WriteLine($"  {difference.Kind}: {difference.ChunkId} - {difference.Detail}");
            }

            if (report.Differences.Count > 100)
            {
                System.Console.WriteLine($"  ... {report.Differences.Count - 100} more differences are in the manifest.");
            }
        }

        if (!printChunks)
        {
            return;
        }

        System.Console.WriteLine("Expected chunks:");
        foreach (var chunk in result.Chunks ?? [])
        {
            var heading = string.Join(
                " / ",
                new[] { chunk.ChapterTitle, chunk.SectionTitle }.Where(static value => !string.IsNullOrWhiteSpace(value)));
            System.Console.WriteLine(
                $"  {chunk.ChunkIndex:D4} {chunk.ChunkId}: source [{chunk.SourceStart?.ToString() ?? "?"}, " +
                $"{chunk.SourceEnd?.ToString() ?? "?"}), {chunk.CharacterCount} characters" +
                (heading.Length == 0 ? string.Empty : $" - {heading}"));
        }
    }
}
