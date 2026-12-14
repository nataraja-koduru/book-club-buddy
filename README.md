# Book Club Buddy

Book Club Buddy is an agentic, retrieval-augmented chat application for exploring and discussing a curated knowledge base of fiction and non-fiction books.

The repository is intended to be both a working software project and a portfolio demonstration for engineering managers and recruiters. It demonstrates modern .NET application architecture, RAG, vector search, agent orchestration, AI safety, observability, and Azure deployment.

## Documentation

| Document | Purpose |
|---|---|
| [Project overview](docs/00-project-overview.md) | Vision, goals, users, scope, and demo narrative |
| [Requirements](docs/01-requirements.md) | Functional and non-functional requirements |
| [System architecture](docs/02-system-architecture.md) | Logical architecture, runtime topology, and technology choices |
| [Agent architecture](docs/03-agent-architecture.md) | Orchestration, tools, conversation flow, and prompt composition |
| [RAG and knowledge base](docs/04-rag-and-knowledge-base.md) | Ingestion, extraction, chunking, embeddings, retrieval, and citations |
| [Data storage design](docs/05-data-storage-design.md) | Qdrant model, metadata, relational data, and storage options |
| [AI safety and security](docs/06-ai-safety-and-security.md) | Input moderation, prompt injection, tool authorization, and output checks |
| [Observability](docs/07-observability.md) | Logs, traces, metrics, and evaluation |
| [Local development](docs/08-local-development.md) | Laptop setup and local provider configuration |
| [Azure deployment](docs/09-azure-deployment.md) | Cloud topology, configuration, security, and deployment |
| [Implementation roadmap](docs/10-implementation-roadmap.md) | Milestones, dependencies, and acceptance criteria |
| [Architecture decisions](docs/11-architecture-decisions.md) | Important decisions and their rationale |
| [Local ingestion low-level design](designs/12-low-level-design.md) | Implemented TXT/Markdown ingestion pipeline and contracts |

## Architecture at a glance

- **Frontend:** React + TypeScript.
- **Backend:** ASP.NET Core Web API.
- **Agent:** logically separate orchestration component, initially hosted in the same ASP.NET Core process.
- **RAG:** independent application capability for ingestion and retrieval.
- **Local development:** Ollama for local model inference and Qdrant for vector search.
- **Azure demo deployment:** Azure OpenAI for chat and embeddings; Azure AI Search is the Microsoft-native vector-search option. Qdrant Cloud is an alternative.
- **Persistence:** Qdrant / Azure AI Search for vectorized book passages; SQLite locally for simple application state. A managed relational database is optional if cloud requirements justify it.
- **Operations:** OpenTelemetry, structured logs, and Application Insights in Azure.

## Important deployment boundary

Ollama is a **developer-laptop-only** option. It is not deployed to Azure. The Azure-hosted application calls Azure OpenAI for model inference. The codebase may contain both provider adapters, but environment configuration determines which adapter is active.

## Getting started

1. Read [Project overview](docs/00-project-overview.md).
2. Review [System architecture](docs/02-system-architecture.md).
3. Follow [Local development](docs/08-local-development.md).
4. Implement the first milestones in the [roadmap](docs/10-implementation-roadmap.md).

### Run the local ingestion console

The first ingestion implementation supports `.txt`, `.md`, and `.markdown` files. Start Qdrant with `docker compose up -d qdrant`, install Ollama, and pull an embedding model (for example, `ollama pull nomic-embed-text`). Then run:

```powershell
$env:Ollama__EmbeddingModel = "nomic-embed-text"
dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj -- ingest "C:\Books\example.md" --book-id example-book --title "Example Book" --author "Example Author" --genre History --book-type nonfiction
```

Add `--dry-run` to read and chunk the source without generating embeddings or writing to Qdrant. See [Local development](docs/08-local-development.md) for configuration and test commands.

Compare the current disk source with Qdrant (read-only by default):

```powershell
dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj -- reconcile "C:\Books\example.md" --book-id example-book --title "Example Book" --author "Example Author"
```

Add `--apply` to repair missing, mismatched, or unexpected chunks. Use `--verbose` on either command to see structured per-chunk staging progress. Every run writes an expected-state JSON manifest under `.bookclubbuddy/manifests` by default; override this with `Ingestion__DirectoryPath`.

## Documentation conventions

These documents describe the intended baseline architecture, not immutable requirements. Update them through normal Git commits or pull requests as implementation decisions evolve. Record consequential changes in `docs/11-architecture-decisions.md`.

## Status

The first local ingestion slice is implemented for TXT and Markdown. PDF extraction, retrieval, chat, and cloud providers remain future work. Verify service availability, pricing, quotas, and provider compatibility before adding cloud implementations.
