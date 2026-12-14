# 08 — Local Development

## Objective

Develop and debug the application on a Windows developer laptop before deploying the demo to Azure. Run application code natively where convenient and run supporting infrastructure locally.

## Local topology

- React/Vite frontend: local development server.
- ASP.NET Core API: local process.
- Agent and RAG modules: loaded in the API process.
- Qdrant: local Docker container.
- Ollama: local process on the developer laptop.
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

Run the pinned local Qdrant service from the repository root:

```powershell
docker compose up -d qdrant
```

The committed `compose.yaml` pins Qdrant and binds REST (`6333`) and gRPC (`6334`) to localhost only. A named volume keeps collection data across container restarts. The ingestion console uses `http://localhost:6334` for Qdrant; `http://localhost:6333` is available for health checks and inspection.

### Ollama

Install Ollama locally and pull model(s) appropriate for the laptop's RAM/VRAM and performance constraints. Select chat and embedding models independently. Model examples should be chosen and validated during setup; do not assume a model will perform acceptably on every laptop.

Typical workflow:
1. Install Ollama.
2. Start the local Ollama service.
3. Pull an embedding model compatible with the available hardware, for example `ollama pull nomic-embed-text`.
4. Configure `Ollama:EmbeddingModel` to the installed model name.
5. Run ingestion and verify embeddings are generated.

### Frontend and backend

- Run the API with the local configuration profile.
- Run the React application with its development server.
- Configure the frontend API base URL through environment-specific frontend configuration.
- Use CORS only for the local development origin.
- Run console applications against the same local service configuration.

## Example local configuration

The ingestion console's `appsettings.json` contains local defaults:

```json
{
  "Ollama": {
    "BaseUrl": "http://localhost:11434",
    "EmbeddingModel": "nomic-embed-text",
    "TimeoutSeconds": 120
  },
  "Qdrant": {
    "Endpoint": "http://localhost:6334",
    "CollectionName": "book_chunks"
  },
  "Ingestion": {
    "TargetTokens": 600,
    "OverlapTokens": 75,
    "UpsertBatchSize": 16,
    "DirectoryPath": ".bookclubbuddy/manifests"
  }
}
```

These settings are bound to validated options. Override them with standard .NET environment variables (for example `$env:Ollama__EmbeddingModel = "your-installed-model"`). No credentials are required for the local endpoints.

### Ingest a book

From the repository root, after starting Qdrant and Ollama:

```powershell
docker compose up -d qdrant
ollama pull nomic-embed-text
$env:Ollama__EmbeddingModel = "nomic-embed-text"
dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj -- --help
dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj -- ingest "C:\Books\example.md" --book-id example-book --title "Example Book" --author "Example Author" --genre History --book-type nonfiction
```

The command requires `--book-id`, `--title`, and `--author`; `--genre` and `--book-type fiction|nonfiction` are optional. `--dry-run` reports file bytes, decoded characters, and chunk IDs/ranges/counts without calling Ollama or Qdrant. Supported extensions are `.txt`, `.md`, and `.markdown`. Every run writes an expected-state JSON manifest (no book text or vectors) to the configured directory. Source ranges are 0-based, end-exclusive UTF-16 offsets into decoded source text, excluding a UTF-8 BOM.

Reconcile the current source with Qdrant:

```powershell
dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj -- reconcile "C:\Books\example.md" --book-id example-book --title "Example Book" --author "Example Author"
```

Reconciliation is read-only by default; `--apply` repairs the stored set and verifies it after commit. A drift report returns exit code 3 when not applied; clean reconciliation and successful repairs return 0. `--verbose` enables structured per-chunk progress after the Qdrant write is acknowledged. An unchanged and complete generation skips embedding; missing, mismatched, or unexpected points are reported and repaired when requested. Reconciliation needs Qdrant and the configured local Ollama model identity; it generates vectors only for a repair.

The default manifest directory is `.bookclubbuddy/manifests` relative to the process working directory. Override it with `$env:Ingestion__DirectoryPath`.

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
- A dry-run reports chunks without requiring a live provider request.
- A sample book can be ingested and re-ingested without duplicate points.
- Read-only reconciliation reports no drift for a complete ingestion; controlled missing/extra/hash mismatch cases are reported, then repaired with `--apply`.
- Qdrant collection dimensions and stored payload fields, source spans, and character counts match the chosen embedding and book metadata.
- A query retrieves expected chunks (once retrieval is implemented).

Console chat, retrieval, and safety smoke tests are future work because those capabilities are not implemented yet.

## Build and tests

```powershell
dotnet build BookClubBuddy.slnx --nologo
dotnet test BookClubBuddy.slnx --filter "TestCategory!=Integration" --nologo
dotnet test tests/BookClubBuddy.Infrastructure.Tests/BookClubBuddy.Infrastructure.Tests.csproj --filter "TestCategory=Integration" --nologo
```

The RAG unit tests do not require local services. Infrastructure integration tests require Docker Desktop with its engine running; Ollama is not used by these automated tests.
