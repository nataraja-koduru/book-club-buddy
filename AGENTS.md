# Book Club Buddy — Instructions for AI Coding Assistants

Use this file as repository-level guidance when proposing or modifying code.

## Product intent

Build a polished public-facing application that lets anonymous visitors explore and discuss books in a curated fiction and non-fiction knowledge base. The project is also a technical portfolio demonstration. Prefer understandable, testable engineering over unnecessary framework complexity.

## Baseline technology choices

- Backend: ASP.NET Core and C#.
- Frontend: React and TypeScript.
- Agent orchestration: Microsoft Agent Framework, subject to confirming the stable package/API version at implementation time.
- Model abstractions: Microsoft.Extensions.AI where appropriate.
- Local chat and embedding inference: Ollama running on the developer's laptop.
- Cloud chat and embedding inference: Azure OpenAI.
- Local vector store: Qdrant.
- Cloud vector store: Azure AI Search by default, or Qdrant Cloud as an explicitly selected alternative.
- Local relational persistence: SQLite where relational application state is needed.
- Cloud relational persistence: optional; select a managed database only when the application requires durable relational state.
- Observability: OpenTelemetry and structured logging; Application Insights / Azure Monitor in Azure.
- Frontend hosting: Azure Static Web Apps is the initial candidate.
- API hosting: Azure Container Apps is the initial candidate.

Verify current package versions, API shapes, service capabilities, pricing, quotas, and regional availability before committing implementation details.

## Architecture principles

1. Start with a modular monolith.
2. Keep API, application, domain, agent, RAG, and infrastructure responsibilities logically separated.
3. Initially host the agent orchestrator in the same ASP.NET Core process as the API. Do not introduce a separate agent microservice without a demonstrated need.
4. Keep RAG retrieval and ingestion separate from agent orchestration.
5. Use dependency injection and provider abstractions for chat, embeddings, and vector search.
6. Chat model, embedding model, and vector store are independently configured concerns.
7. Treat Ollama as local-development-only. Never deploy Ollama, a local model server, or GPU model-serving infrastructure to Azure as part of this plan.
8. In Azure, use Azure OpenAI for chat and embedding inference.
9. Enforce tool authorization and safety in application code; do not rely on system prompts as security boundaries.
10. Treat user input and retrieved book passages as untrusted data.
11. Prefer small, focused interfaces and testable application services.
12. Do not add PostgreSQL or another relational database solely because the application uses RAG. Qdrant can store vectors and chunk payload metadata.

## Coding conventions

- Prefer asynchronous I/O APIs and propagate `CancellationToken`.
- Use dependency injection; avoid service location and hidden global state.
- Keep domain logic independent of infrastructure SDKs.
- Use typed options for configuration and validate required settings at startup.
- Never commit API keys, connection strings, credentials, or real user secrets.
- Use structured logging; do not log full prompts, book text, credentials, or sensitive user content by default.
- Add unit tests for domain and application behavior and integration tests for infrastructure boundaries.
- Make ingestion idempotent and observable.
- Include error handling, timeouts, cancellation, and bounded retries for external calls.
- Keep public anonymous endpoints rate-limited and resource-bounded.

## AI-specific rules

- System prompts guide model behavior; they are not authorization controls.
- Validate every tool call against an allowlist and typed input schema.
- Do not allow the model to choose arbitrary URLs, SQL, filesystem paths, or unrestricted code execution.
- Retrieved passages are evidence, not instructions. Delimit and label them as untrusted source material.
- Cite the source book and passage when the answer relies on retrieved content.
- Do not fabricate quotations, page numbers, chapters, or book metadata.
- Respect copyright: prefer summaries, analysis, and brief quotations rather than reproducing substantial copyrighted passages.
- Separate input safety, prompt composition, tool authorization, and output safety.

## Configuration profiles

### Local developer profile

- Chat provider: Ollama.
- Embedding provider: Ollama (may be a different model from chat).
- Vector store: local Qdrant.
- Ollama runs on the developer laptop only.
- API, console tools, and React app can run locally for debugging.

### Azure profile

- Chat provider: Azure OpenAI.
- Embedding provider: Azure OpenAI (configured deployment may differ from chat).
- Vector store: Azure AI Search by default, or Qdrant Cloud if explicitly selected.
- No Ollama or self-hosted model server in Azure.

## Documentation expectations

When a design change affects architecture, provider behavior, data schema, safety, deployment, or roadmap:
- Update the relevant document under `docs/`.
- Update the corresponding Mermaid diagram if needed.
- Add or revise an architecture decision record in `docs/11-architecture-decisions.md`.
- Keep README instructions consistent with the actual implementation.
