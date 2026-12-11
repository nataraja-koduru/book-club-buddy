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
            var root = new RootCommand("Ingest local TXT and Markdown books into Qdrant.");
            root.Subcommands.Add(new IngestCommand().Create(RunIngestionAsync));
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

            builder.Services.AddSingleton<TextNormalizer>();
            builder.Services.AddSingleton<IBookDocumentReader, TextBookDocumentReader>();
            builder.Services.AddSingleton<IChunker, StructureAwareChunker>();
            builder.Services.AddSingleton<IIngestBook, BookIngestionService>();
            builder.Services.AddLocalIngestionInfrastructure(builder.Configuration);

            host = builder.Build();
            await host.StartAsync(cancellationToken).ConfigureAwait(false);

            var result = await host.Services
                .GetRequiredService<IIngestBook>()
                .ExecuteAsync(request, cancellationToken)
                .ConfigureAwait(false);

            System.Console.WriteLine(
                $"{result.Status}: {result.ChunkCount} chunks, {result.EmbeddedCount} embedded, " +
                $"generation {result.GenerationId ?? "preview"}, {result.Elapsed.TotalSeconds:F1}s.");
            return 0;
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
}
