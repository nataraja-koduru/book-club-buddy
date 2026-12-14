# 11 — Architecture Decisions

This document records the current baseline decisions. Add dated entries when a decision changes. These are project decisions, not claims that one technology is universally best.

## ADR-001 — Start with a modular monolith

**Status:** Accepted

**Decision:** Keep API, application, agent, RAG, and infrastructure modules in one ASP.NET Core deployment initially. The agent orchestrator is logically separate but physically hosted in the API process.

**Rationale:** The project is a demo and learning vehicle. A modular monolith reduces operational complexity while retaining clear boundaries.

**Consequences:** Modules need disciplined project references and interfaces. Extraction into services remains possible later.

## ADR-002 — Separate agent orchestration from RAG

**Status:** Accepted

**Decision:** Agent orchestration coordinates the workflow; RAG owns ingestion and retrieval.

**Rationale:** Retrieval is useful outside an agent and should be independently testable. The agent should not know vector-store implementation details.

**Consequences:** Define application-facing retrieval interfaces and return source metadata with passages.

## ADR-003 — Use local Ollama only for developer setup

**Status:** Accepted

**Decision:** Ollama is a local laptop provider. Azure-hosted environments use Azure OpenAI. No self-hosted LLM or GPU inference service is planned for Azure.

**Rationale:** The user clarified that local model hosting is intended only for developer setup, not cloud hosting.

**Consequences:** Keep Ollama adapter/configuration for local development. Add production startup validation that disallows Ollama. Do not provision Azure GPU resources or model-serving containers.

## ADR-004 — Abstract chat and embedding providers independently

**Status:** Accepted

**Decision:** Configure chat and embedding generation separately.

**Rationale:** They have different performance, model, and deployment requirements. A chat model change does not automatically imply an embedding model change.

**Consequences:** Store embedding model/version metadata and ensure a collection/index uses a compatible embedding space.

## ADR-005 — Use Qdrant locally; prefer Azure AI Search in Azure

**Status:** Accepted baseline; cloud alternative remains open

**Decision:** Use Qdrant for local development. Use Azure AI Search as the default Microsoft-native cloud option. Qdrant Cloud is an acceptable alternative if it better fits the demo.

**Rationale:** Qdrant is convenient for hands-on local vector database learning; Azure AI Search integrates naturally into an Azure-hosted architecture.

**Consequences:** Implement a vector-store abstraction. Switching stores requires index/collection provisioning and data migration/re-ingestion as appropriate.

## ADR-006 — PostgreSQL is optional

**Status:** Accepted

**Decision:** Do not add PostgreSQL solely to support RAG. Qdrant stores vectors and chunk payload metadata. Add relational storage only for concrete transactional application needs.

**Rationale:** A separate relational database is not inherently required for semantic retrieval.

**Consequences:** Start with Qdrant payloads and, if needed, SQLite for local relational state. Revisit managed relational storage when sessions, catalog administration, or audit workflows require it.

## ADR-007 — Use one orchestrator and a small tool set

**Status:** Accepted

**Decision:** Start with one agent orchestrator and explicit tools rather than multiple autonomous agents.

**Rationale:** Easier to reason about, secure, test, and demonstrate.

**Consequences:** Add new tools only for distinct capabilities and keep each tool narrowly scoped.

## ADR-008 — Safety is separate from prompt composition

**Status:** Accepted

**Decision:** Implement input safety, prompt composition, tool authorization, and output safety as separate concerns.

**Rationale:** System prompts guide model behavior but cannot enforce application security or guarantee moderation.

**Consequences:** Run input safety before prompt composition and tool execution. Validate/authorize every tool call in code. Run output checks before returning the answer.

## ADR-009 — Public access is anonymous but bounded

**Status:** Accepted

**Decision:** The initial web app supports anonymous visitors, with server-controlled session context and abuse controls.

**Rationale:** Low-friction public demos are useful for recruiters, but anonymous access must not permit unbounded resource consumption or cross-session access.

**Consequences:** Add rate limits, request/token budgets, session isolation, and restricted admin/ingestion endpoints.

## ADR-010 — Keep first book ingestion local and independently runnable

**Status:** Accepted

**Decision:** Implement the first ingestion slice as a separate console application using the existing RAG, Application, Domain, and Infrastructure projects. Support TXT and Markdown first; use local Ollama for embeddings and Qdrant's `book_chunks` collection for vectors and payloads. Stage a deterministic generation before activating it, and keep ingestion out of the Agent and Web API.

**Rationale:** A focused local workflow validates extraction, chunking, embeddings, and vector persistence without coupling those concerns to chat or deployment infrastructure. TXT/Markdown are practical first formats and do not provide reliable page boundaries.

**Consequences:** PDF, retrieval, and cloud providers remain later work. Qdrant does not provide a transaction spanning generation activation and removal of old points, so the adapter uses deterministic IDs and retryable cleanup rather than claiming fully atomic replacement. RAG unit tests use fakes; Qdrant integration tests use Testcontainers.

## ADR-011 — Persist expected ingestion state and reconcile against Qdrant

**Status:** Accepted

**Decision:** Write a versioned local JSON manifest for every ingest, dry-run, and reconciliation run. The manifest contains the expected chunk set and source metadata, but no chunk text or vectors. Provide read-only reconciliation by default and require `--apply` to repair Qdrant. Persist 0-based, end-exclusive UTF-16 source offsets (excluding a decoded UTF-8 BOM) in chunk metadata and manifests.

**Rationale:** A matching generation fingerprint alone cannot detect missing, altered, or unexpected vector points. A manifest makes the expected state inspectable and leaves a run record without introducing a relational database or duplicating copyrighted book text.

**Consequences:** Qdrant point listing must paginate by book, compare chunk hashes/metadata/model identity, and verify after repair. Ingestion also checks stored state before returning `Unchanged`. Manifests default to a configurable Git-ignored local directory. Per-chunk debug logs report metadata only, after the corresponding Qdrant batch is acknowledged.

## Open decisions

- Exact .NET target framework and package versions at implementation start.
- Exact Microsoft Agent Framework APIs/packages after checking current stable status.
- Chat and embedding model choices based on laptop hardware and evaluation.
- Whether cloud vector search will use Azure AI Search or Qdrant Cloud for the first public deployment.
- Whether anonymous conversations need durable persistence across API restarts/instances.
- Whether original source documents need Blob Storage in the first release.
- Exact moderation provider, thresholds, and policy categories.
- Exact public hosting tier and cost based on current Azure pricing and quotas.
