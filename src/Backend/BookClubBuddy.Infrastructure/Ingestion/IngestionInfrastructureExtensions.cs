using BookClubBuddy.Application.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Qdrant.Client;

namespace BookClubBuddy.Infrastructure.Ingestion;

public static class IngestionInfrastructureExtensions
{
    public static IServiceCollection AddLocalIngestionInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<OllamaOptions>()
            .Bind(configuration.GetSection(OllamaOptions.SectionName))
            .Validate(options => options.BaseUrl.IsAbsoluteUri, "Ollama:BaseUrl must be an absolute URI.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.EmbeddingModel), "Ollama:EmbeddingModel is required.")
            .Validate(options => options.TimeoutSeconds > 0, "Ollama:TimeoutSeconds must be positive.")
            .ValidateOnStart();

        services
            .AddOptions<QdrantOptions>()
            .Bind(configuration.GetSection(QdrantOptions.SectionName))
            .Validate(options => options.Endpoint.IsAbsoluteUri, "Qdrant:Endpoint must be an absolute URI.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.CollectionName), "Qdrant:CollectionName is required.")
            .ValidateOnStart();

        services
            .AddOptions<IngestionManifestOptions>()
            .Bind(configuration.GetSection(IngestionManifestOptions.SectionName))
            .Validate(options => !string.IsNullOrWhiteSpace(options.DirectoryPath),
                "Ingestion:DirectoryPath for manifests must not be empty.")
            .ValidateOnStart();

        services.AddSingleton<IIngestionManifestStore, FileIngestionManifestStore>();
        services.AddSingleton<IOllamaApiClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<OllamaOptions>>().Value;
            return new OllamaApiClient(options.BaseUrl, options.EmbeddingModel);
        });
        services.AddSingleton<IEmbeddingGenerator, OllamaEmbeddingGenerator>();
        services.AddSingleton(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<QdrantOptions>>().Value;
            return new QdrantClient(options.Endpoint);
        });
        services.AddSingleton<IBookChunkStore, QdrantBookChunkStore>();
        return services;
    }
}
