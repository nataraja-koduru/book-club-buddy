# Copilot instructions

## Repository state

Book Club Buddy is an initial ASP.NET Core modular-monolith scaffold. The backend solution currently builds, but most projects contain only `Class1.cs` placeholders and the API still has the default weather forecast endpoint. The console applications also print only `Hello, World!`. Build new behavior around the documented architecture rather than assuming the placeholder surfaces are complete.

There is no React frontend or test project in the repository yet.

## Build and run

- Build the complete solution: `dotnet build BookClubBuddy.slnx --nologo`
- Run the API: `dotnet run --project src/Backend/BookClubBuddy.Api/BookClubBuddy.Api.csproj`
- Launch with the HTTPS profile: `dotnet run --project src/Backend/BookClubBuddy.Api/BookClubBuddy.Api.csproj --launch-profile https`
- Run the chat console: `dotnet run --project src/Console/BookClubBuddy.Chat.Console/BookClubBuddy.Chat.Console.csproj`
- Run the ingestion console: `dotnet run --project src/Console/BookClubBuddy.Ingestion.Console/BookClubBuddy.Ingestion.Console.csproj`

The API launch profile uses `http://localhost:5072` and `https://localhost:7266`. OpenAPI is mapped only in Development.

There are currently no test projects or test packages. When test projects are added, use `dotnet test <test-project.csproj>` for one project and `dotnet test <test-project.csproj> --filter FullyQualifiedName~<TestName>` for one test or test class. Use `dotnet test BookClubBuddy.slnx --nologo` for the full solution after test projects exist.

No dedicated lint or format configuration is present. Do not add lint tooling unless the implementation change requires it.

## Architecture

- `src/Backend/BookClubBuddy.Api`: ASP.NET Core composition root and HTTP boundary. It references Application, Agent, RAG, and Infrastructure.
- `src/Backend/BookClubBuddy.Application`: use cases and application-facing interfaces. It should depend only on Domain for core types.
- `src/Backend/BookClubBuddy.Domain`: provider-independent entities and rules. It must not reference agent SDKs or infrastructure implementations.
- `src/Backend/BookClubBuddy.Agent`: agent orchestration and allowlisted tool coordination. It currently references Application and RAG.
- `src/Backend/BookClubBuddy.RAG`: ingestion and retrieval behavior. It currently references Application.
- `src/Backend/BookClubBuddy.Infrastructure`: provider implementations for chat, embeddings, vector search, persistence, blob storage, and safety.
- `src/Console/BookClubBuddy.Chat.Console` and `BookClubBuddy.Ingestion.Console`: developer entry points that should reuse backend application services rather than duplicate orchestration.

Keep these as logical modules in one deployable API process. Do not create separate agent or RAG services, microservices, or circular project references without a demonstrated scaling or deployment need.

The runtime request path is: API validation and anonymous-session/rate-limit handling -> input safety -> agent orchestration -> RAG retrieval -> provider chat completion -> output safety -> cited response.

## MCP servers

- Use Playwright MCP for browser-based validation of the React application when it exists, especially catalog selection, chat loading/error states, source citation rendering, and responsive or accessible interactions. Keep browser automation focused on user-visible acceptance flows rather than duplicating unit or API coverage.
- Use GitHub MCP for repository issues, pull requests, branches, commits, Actions runs, and workflow/job context. Prefer narrow searches and existing pull request or issue references instead of broad repository scans.

## Provider and configuration boundaries

Keep chat completion, embeddings, vector search, content safety, relational persistence, and blob/document storage behind independent interfaces and typed options.

- Local: Ollama for chat and embeddings, Qdrant for vectors, and optional SQLite for local relational state.
- Azure: Azure OpenAI for chat and embeddings, Azure AI Search as the default vector store (Qdrant Cloud is an explicit alternative), and managed identity/Key Vault for credentials.

Chat and embedding providers are separately configured. A chat model change normally does not require re-indexing; changing an embedding model requires a compatible collection/index and re-embedding.

Ollama is local-development-only and must never be configured as an Azure-hosted inference service. Actual endpoints, model names, and credentials belong in `appsettings.*`, environment variables, or user secrets, not source.

## RAG conventions

RAG is a separate capability from agent orchestration:

- Ingestion supports PDF, TXT, and Markdown initially. EPUB comes only after the basic pipeline is stable.
- Use structure-aware chunking, stable chunk IDs, content hashes, extraction/chunking versions, and embedding model/version metadata.
- Preserve enough chunk metadata to identify book, chapter/section, reliable page range, chunk index, source document, and content rights.
- Ingestion must be idempotent. Re-running or re-indexing must not leave unintended duplicate or stale chunks.
- Retrieval should use bounded top-K, metadata filters where applicable, and actual source IDs so responses can cite the retrieved evidence.
- Vectors from incompatible embedding models or dimensions must not be mixed in the same collection/index.

## Agent and safety conventions

Use one small, controlled agent orchestrator and a strict allowlist of typed tools. Candidate initial tools are `SearchBooks`, `RetrieveBookPassages`, `CompareBookConcepts`, `GetBookDetails`, `GenerateDiscussionQuestions`, and `GetConversationContext`.

- Validate every tool call in application code against a typed schema and authorization policy.
- Never expose arbitrary SQL, shell, filesystem, URL fetching, or code execution tools.
- Keep conversation context bounded and store anonymous session state server-side.
- Treat user input and retrieved passages as untrusted. Retrieved text belongs in a delimited evidence section, not in system instructions.
- Do not use system prompts as authorization; input safety precedes prompt composition/tool use and output safety follows generation.
- If retrieval fails or evidence is weak, return an honest controlled fallback rather than inventing sources or citations.
- Apply request limits, model token budgets, retrieval result limits, timeouts, cancellation, and bounded retries.
- Do not log full prompts, retrieved book text, session tokens, credentials, or sensitive user content.
- Respect copyright: prefer summaries and analysis, brief quotations where appropriate, and no large verbatim excerpts.

## Documentation and decisions

Read `README.md`, `AGENTS.md`, and `docs/` before implementing a feature across architecture, providers, storage, safety, deployment, or roadmap behavior.

When implementation changes architecture, provider behavior, data schema, safety, deployment, or roadmap:

- Update the relevant document under `docs/`.
- Update or add the corresponding Mermaid diagram under `docs/diagrams/` when runtime or component relationships change.
- Add or revise the consequential decision in `docs/11-architecture-decisions.md`.
- Keep `README.md` setup and architecture instructions consistent.
