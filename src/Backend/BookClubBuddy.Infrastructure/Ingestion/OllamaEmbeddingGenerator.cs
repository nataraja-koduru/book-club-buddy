using BookClubBuddy.Application.Ingestion;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace BookClubBuddy.Infrastructure.Ingestion;

public sealed class OllamaEmbeddingGenerator(
    IOllamaApiClient client,
    IOptions<OllamaOptions> options) : IEmbeddingGenerator
{
    private readonly SemaphoreSlim _identityLock = new(1, 1);
    private EmbeddingModelIdentity? _modelIdentity;

    public async Task<EmbeddingModelIdentity> GetModelIdentityAsync(CancellationToken cancellationToken)
    {
        if (_modelIdentity is not null)
        {
            return _modelIdentity;
        }

        await _identityLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_modelIdentity is not null)
            {
                return _modelIdentity;
            }

            using var timeout = CreateTimeoutToken(cancellationToken);
            var models = await client.ListLocalModelsAsync(timeout.Token).ConfigureAwait(false);
            var configuredModel = options.Value.EmbeddingModel;
            var model = models.FirstOrDefault(candidate =>
                candidate.Name.Equals(configuredModel, StringComparison.OrdinalIgnoreCase) ||
                (!configuredModel.Contains(':') &&
                 candidate.Name.StartsWith($"{configuredModel}:", StringComparison.OrdinalIgnoreCase)));
            if (model is null)
            {
                throw new InvalidOperationException(
                    $"Ollama embedding model '{configuredModel}' is not installed. Pull the model with Ollama and retry.");
            }

            _modelIdentity = new EmbeddingModelIdentity(model.Name, model.Digest);
            return _modelIdentity;
        }
        finally
        {
            _identityLock.Release();
        }
    }

    public async Task<GeneratedEmbedding> GenerateAsync(
        string text,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var identity = await GetModelIdentityAsync(cancellationToken).ConfigureAwait(false);
        using var timeout = CreateTimeoutToken(cancellationToken);
        var response = await client.EmbedAsync(text, timeout.Token).ConfigureAwait(false);
        if (response.Embeddings.Count == 0)
        {
            throw new InvalidDataException("Ollama returned no embedding vector.");
        }

        return new GeneratedEmbedding(response.Embeddings[0], identity.Model, identity.Version);
    }

    private CancellationTokenSource CreateTimeoutToken(CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        return source;
    }
}
