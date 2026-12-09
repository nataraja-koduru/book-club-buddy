# 02 — System Architecture

## Architectural style

Start with a **modular monolith**. The backend is one ASP.NET Core application with clear logical modules. The agent orchestrator is a separate logical component, but initially runs in the same operating-system process and deployment unit as the API.

This avoids premature distributed-system complexity while preserving boundaries that can later be extracted if there is a demonstrated need.

## Logical layers and modules

| Module | Responsibility |
|---|---|
| Web/API | HTTP endpoints, request/response contracts, authentication/session boundary, rate limiting |
| Application | Use cases, orchestration of application workflows, interfaces for infrastructure capabilities |
| Domain | Core entities and rules that do not depend on external SDKs |
| Agent | Agent workflow, tool selection/execution coordination, conversation handling, prompt construction |
| RAG | Book extraction pipeline, chunking, embedding orchestration, retrieval, source mapping |
| Infrastructure | Implementations for LLM, embedding, vector store, relational persistence, blob storage, safety providers |
| Console tools | Ingestion and chat developer entry points reusing application services |
| Frontend | React UI and client-side state |

## Runtime topology

### Local developer topology

- React/Vite runs on the developer laptop.
- ASP.NET Core API runs locally and hosts API, application, agent, and RAG runtime components in one process.
- Qdrant runs locally, typically as a Docker container.
- Ollama runs locally on the developer laptop (native installation or local container, depending on the developer setup).
- The ingestion and chat console applications run locally and reuse the same application services.
- SQLite may be used for local relational state if required.

### Azure demo topology

- React static assets are hosted by Azure Static Web Apps (initial candidate).
- ASP.NET Core API is hosted by Azure Container Apps (initial candidate).
- The API process contains application, agent, RAG, and safety orchestration modules.
- Azure OpenAI provides cloud chat and embedding inference.
- Azure AI Search is the preferred Microsoft-native vector-search option; Qdrant Cloud is an alternative.
- Blob Storage may hold original source files when needed.
- A managed relational database is optional, not a prerequisite for RAG.
- Key Vault and managed identity should be used for secrets and service access where supported.
- Application Insights / Azure Monitor receives telemetry.

**There is no Azure-hosted Ollama, self-hosted model server, or GPU inference workload in this architecture.**

## Component interaction

1. The browser sends a message to the ASP.NET Core API.
2. API validates the request, resolves the anonymous session, and applies request limits.
3. Input safety checks run before prompt composition and agent tool execution.
4. Agent orchestrator determines the workflow and may call the RAG retrieval service or approved tools.
5. RAG queries the configured vector store and returns passages with metadata.
6. Prompt builder composes system instructions, conversation context, user message, and clearly delimited retrieved evidence.
7. Configured chat provider generates a response.
8. Output safety checks run before the response is returned.
9. API returns answer and source references to the browser.

## Provider abstraction boundaries

Keep these concerns independent:

- Chat completion provider.
- Embedding generation provider.
- Vector store provider.
- Content safety provider.
- Optional relational persistence provider.
- Optional blob/document storage provider.

Changing the vector store does not necessarily mean changing the chat model. Changing the embedding model usually requires a new compatible index/collection and re-embedding the corpus.

## Suggested solution layout

```text
src/
  BookClubBuddy.Api/
  BookClubBuddy.Application/
  BookClubBuddy.Domain/
  BookClubBuddy.Agent/
  BookClubBuddy.RAG/
  BookClubBuddy.Infrastructure/
  BookClubBuddy.Chat.Console/
  BookClubBuddy.Ingestion.Console/
  book-club-buddy-web/

tests/
  BookClubBuddy.Domain.Tests/
  BookClubBuddy.Application.Tests/
  BookClubBuddy.Agent.Tests/
  BookClubBuddy.RAG.Tests/
  BookClubBuddy.Infrastructure.Tests/
  BookClubBuddy.Integration.Tests/
  BookClubBuddy.Evaluation.Tests/

docs/
deploy/
```

Names can be adjusted to match the final solution conventions. Avoid circular project references. Domain should not reference infrastructure or agent SDKs.

## Technology baseline

| Concern | Initial choice | Notes |
|---|---|---|
| Backend | ASP.NET Core / C# | Confirm target framework and support policy at project start |
| Frontend | React + TypeScript | Vite is suitable for local development |
| Agent | Microsoft Agent Framework | Confirm stable package/API status before implementation |
| Model abstractions | Microsoft.Extensions.AI | Use where it simplifies provider portability |
| Local LLM | Ollama | Developer laptop only |
| Cloud LLM | Azure OpenAI | Cloud deployment |
| Local vector store | Qdrant | Docker/local service |
| Cloud vector store | Azure AI Search | Qdrant Cloud is an alternative |
| Local relational data | SQLite | Optional |
| Cloud relational data | Managed database | Add only when justified |
| Telemetry | OpenTelemetry | Export to Application Insights in Azure |

## Evolution path

Keep interfaces and modules clean, but do not split the agent or RAG modules into separate services until there is a concrete reason such as independent scaling, separate deployment ownership, or operational isolation.
