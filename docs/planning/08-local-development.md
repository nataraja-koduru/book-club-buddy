# 08 — Local Development

## Objective

Develop and debug the application on a Windows developer laptop before deploying the demo to Azure. Run application code natively where convenient and run supporting infrastructure locally.

## Local topology

- React/Vite frontend: local development server.
- ASP.NET Core API: local process.
- Agent and RAG modules: loaded in the API process.
- Qdrant: local Docker container.
- Ollama: local laptop process or local container.
- SQLite: local file if relational persistence is needed.
- Console ingestion and chat applications: local processes.

Ollama is for local development only. Do not deploy it to Azure.

## Prerequisites

Install and verify:
- Git.
- Supported .NET SDK selected for the project.
- Node.js LTS and package manager.
- Docker Desktop.
- Ollama.
- IDE/editor of choice.
- Optional: Qdrant dashboard/client and API testing tool.

Confirm exact SDK and package versions at project bootstrap and record them in repository configuration.

## Local services

### Qdrant

Run Qdrant using the official container image and documented ports. Keep data in a named Docker volume so collection data survives container restarts. Do not expose the service publicly.

Illustrative local Docker Compose service:

```yaml
services:
  qdrant:
    image: qdrant/qdrant:latest
    ports:
      - "6333:6333"
      - "6334:6334"
    volumes:
      - qdrant_data:/qdrant/storage

volumes:
  qdrant_data:
```

For repeatable environments, pin a tested Qdrant image version rather than using `latest` in the committed production-like configuration.

### Ollama

Install Ollama locally and pull model(s) appropriate for the laptop's RAM/VRAM and performance constraints. Select chat and embedding models independently. Model examples should be chosen and validated during setup; do not assume a model will perform acceptably on every laptop.

Typical workflow:
1. Install Ollama.
2. Start the local Ollama service.
3. Pull a chat model compatible with the available hardware.
4. Pull an embedding model.
5. Configure the application to use the local Ollama endpoint.
6. Run a short chat and embedding smoke test.

### Frontend and backend

- Run the API with the local configuration profile.
- Run the React application with its development server.
- Configure the frontend API base URL through environment-specific frontend configuration.
- Use CORS only for the local development origin.
- Run console applications against the same local service configuration.

## Example local configuration

Illustrative `appsettings.Development.json`:

```json
{
  "AI": {
    "ChatProvider": "Ollama",
    "EmbeddingProvider": "Ollama"
  },
  "VectorStore": {
    "Provider": "Qdrant",
    "Endpoint": "http://localhost:6333",
    "CollectionName": "book_chunks"
  }
}
```

Keep actual model names, optional credentials, and machine-specific endpoints in configuration or user secrets as appropriate. Never commit secrets.

## Debugging strategy

1. Debug ingestion first and inspect extracted text and chunks.
2. Verify Qdrant point counts and payloads.
3. Test retrieval independently of the LLM.
4. Test chat completion independently of RAG.
5. Run the console chat application through the full agent pipeline.
6. Add the web UI after the backend vertical slice works.

This sequence isolates failures and avoids debugging frontend, orchestration, retrieval, and model behavior simultaneously.

## Local smoke tests

- Qdrant health endpoint responds.
- Ollama responds and the selected models are available.
- API health endpoint responds.
- Embedding generation returns the expected vector shape.
- A sample book can be ingested idempotently.
- A query retrieves expected chunks.
- Console chat returns a grounded answer with source metadata.
- Input and output safety paths execute.
