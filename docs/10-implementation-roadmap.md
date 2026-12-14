# 10 — Implementation Roadmap

## Delivery approach

Build incrementally, with a working vertical slice at each milestone. Keep the first implementation local. Deploy to Azure after the core ingestion, retrieval, and chat path is reliable.

## Milestone 0 — Repository and foundation

Tasks:
- Create Git repository and solution structure.
- Add documentation and `AGENTS.md`.
- Add build/test conventions and `.gitignore`.
- Create .NET projects and React app skeleton.
- Add configuration options and dependency injection composition roots.

Acceptance:
- All projects build.
- Tests run in CI.
- No secrets are committed.
- README explains how to start the skeleton.

## Milestone 1 — Local infrastructure

Tasks:
- Start local Qdrant.
- Install/configure local Ollama.
- Choose a chat model and embedding model appropriate for laptop hardware.
- Add health checks and provider connectivity tests.
- Add typed configuration for chat, embeddings, and vector store.

Acceptance:
- API can connect to Qdrant and Ollama.
- Chat completion and embedding smoke tests pass.
- Provider configuration is not hardcoded.

## Milestone 2 — Book ingestion

Tasks:
- Implement source registration and extraction for TXT/Markdown and text-based PDF.
- Normalize text.
- Preserve chapter/section/page metadata where available.
- Implement structure-aware chunking.
- Generate embeddings.
- Upsert points into Qdrant.
- Add deterministic IDs/content hashes and ingestion reports.

Acceptance:
- A sample book is ingested.
- Chunk payloads can be inspected.
- Re-running ingestion does not create unintended duplicates.
- Extraction and indexing failures are reported clearly.

## Milestone 3 — Retrieval without an agent

Tasks:
- Implement `RetrieveBookPassages`.
- Add book metadata filters.
- Build a small set of representative questions.
- Inspect retrieved passages and tune chunking/top-K.

Acceptance:
- Retrieval returns relevant passages for the evaluation questions.
- Source metadata is preserved.
- Empty/weak retrieval is handled honestly.

## Milestone 4 — RAG chat console

Tasks:
- Implement prompt composition.
- Call the chat provider with retrieved evidence.
- Return source references.
- Add bounded conversation context.
- Build the console chat application using application services.

Acceptance:
- A user can ask a question and receive a grounded answer.
- Sources identify the actual indexed book/chapter/page metadata.
- The model does not invent citations when evidence is missing.

## Milestone 5 — Agent tools and orchestration

Tasks:
- Introduce the agent orchestrator.
- Add a small allowlisted tool set.
- Validate tool schemas and authorization.
- Support book lookup, passage retrieval, cross-book comparison, and discussion questions.
- Trace agent/tool execution.

Acceptance:
- The agent selects appropriate tools for representative tasks.
- Unauthorized/malformed tool calls are rejected by application code.
- Tool and retrieval behavior is observable.

## Milestone 6 — Safety and evaluation

Tasks:
- Add input validation and moderation abstraction.
- Add prompt-injection defenses for user messages and retrieved content.
- Add output safety checks.
- Add rate limits and request budgets.
- Build safety and grounding evaluation cases.

Acceptance:
- Input safety runs before prompt composition/tool execution.
- Tool authorization is independent of the system prompt.
- Output checks run before response delivery.
- Adversarial tests are repeatable.

## Milestone 7 — API and anonymous sessions

Tasks:
- Expose chat and book catalog endpoints.
- Add server-controlled anonymous sessions.
- Add CORS, rate limits, request-size limits, and error contracts.
- Ensure console and API reuse the same application/agent services.

Acceptance:
- API can serve a complete chat request.
- Session context is isolated.
- Anonymous traffic is bounded.

## Milestone 8 — React web application

Tasks:
- Build book selection/catalog view.
- Build chat experience.
- Display streaming/loading/error states as appropriate.
- Display source citations.
- Add responsive and accessible interaction patterns.

Acceptance:
- A visitor can select a book and discuss it.
- Source references are visible and useful.
- UI handles errors, empty retrieval, and moderation responses.

## Milestone 9 — Azure provider and deployment

Tasks:
- Implement/configure Azure OpenAI chat and embedding adapters.
- Implement Azure AI Search adapter or configure Qdrant Cloud.
- Add production configuration validation.
- Provision hosting, identity, Key Vault, and telemetry.
- Add GitHub Actions deployment pipeline.

Acceptance:
- Azure deployment uses Azure OpenAI; it does not attempt to connect to Ollama.
- Vector search works in the selected cloud store.
- Secrets are not committed.
- Health checks, telemetry, safety, and rate limits work in the hosted environment.

## Milestone 10 — Portfolio polish

Tasks:
- Add polished landing experience and sample prompts.
- Add architecture diagrams and screenshots.
- Add a short demo script and sample book collection.
- Add evaluation results and known limitations.
- Document cost-conscious deployment and teardown.

Acceptance:
- A recruiter can understand the problem, architecture, and key engineering decisions quickly.
- The public demo has clear usage boundaries and does not expose administrative functionality.
- Repository instructions allow another developer to run the project.

## Definition of done for a milestone

- Code builds and tests pass.
- Configuration and secrets are handled safely.
- Documentation is updated.
- Relevant telemetry is present.
- Known limitations are recorded.
- The feature can be demonstrated end-to-end.

## Current implementation status

- The solution includes the initial local ingestion vertical slice for TXT and Markdown, using the existing ingestion console, RAG, Application, Domain, and Infrastructure projects. PDF remains out of scope for this first implementation.
- TXT/Markdown extraction, normalization with source spans, structure-aware chunking, Ollama embeddings, Qdrant `book_chunks` storage, deterministic generation IDs, and stage/commit/cleanup behavior are implemented.
- Each run emits a JSON expected-state manifest and exposes source file/chunk details; the console can compare and explicitly repair disk-vs-Qdrant drift.
- RAG unit tests run without external services. Qdrant integration tests are present but require a running Docker Engine; completing a real Qdrant/Ollama end-to-end smoke test remains environment-dependent.
- Retrieval, API health checks, chat, React, and Azure provider implementations remain future milestones.
