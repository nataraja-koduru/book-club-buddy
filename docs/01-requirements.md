# 01 — Requirements

## Functional requirements

### FR-01: Book discovery and selection
The web application shall allow a visitor to browse or select books available in the knowledge base. The initial experience may use a curated catalog rather than a complex discovery engine.

### FR-02: Conversational discussion
The visitor shall be able to ask questions and follow up within a conversation. Conversation state shall be bounded and isolated by session.

### FR-03: Grounded answers
When a question concerns the indexed collection, the application shall retrieve relevant book passages and use them as grounding context.

### FR-04: Source attribution
Where retrieval supports an answer, the response should identify the source book and available location metadata such as chapter, section, or page. The application must not invent page numbers or quotations.

### FR-05: Cross-book comparison
The application should support comparison questions across selected books, using retrieval from each relevant title.

### FR-06: Discussion assistance
The application should support generating book-club discussion questions, themes, character analyses, and summaries, subject to retrieval quality and copyright constraints.

### FR-07: Book ingestion
An authorized operator shall be able to ingest a book through a .NET console application. The pipeline shall extract text, normalize it, chunk it, generate embeddings, and index chunks with metadata.

### FR-08: Re-ingestion
The ingestion process shall be repeatable and should avoid duplicate records. Changes to source content, chunking rules, or embedding model shall be detectable.

### FR-09: Provider configuration
The application shall support:
- Local chat inference using Ollama on the developer laptop.
- Cloud chat inference using Azure OpenAI.
- Independently configured embedding provider/model.
- Local Qdrant and a cloud vector-store option (Azure AI Search or Qdrant Cloud).

### FR-10: Safety
The application shall validate inputs, moderate content according to configured policy, constrain tool calls, and inspect generated output where appropriate.

### FR-11: Observability
The application shall record operational logs, traces, and metrics for API requests, agent execution, retrieval, model calls, safety checks, and ingestion.

## Non-functional requirements

### NFR-01: Maintainability
Use modular boundaries, dependency injection, typed configuration, and automated tests.

### NFR-02: Responsiveness
Apply timeouts, cancellation, bounded retrieval sizes, and token limits. Define performance targets after measuring the first working vertical slice.

### NFR-03: Reliability
External service failures shall produce controlled errors. Retry only transient failures and avoid retrying non-idempotent operations blindly.

### NFR-04: Security
Use HTTPS in hosted environments, protect secrets, validate inputs, enforce rate limits, and authorize tools in application code.

### NFR-05: Privacy
Avoid collecting unnecessary personal information. Do not log full user prompts, retrieved book passages, secrets, or session tokens by default.

### NFR-06: Cost control
Use bounded anonymous sessions, request limits, model token budgets, retrieval limits, and suitable low-cost hosting options. Verify current Azure pricing and free quotas before deployment.

### NFR-07: Portability
Keep provider-specific SDKs behind infrastructure adapters and application abstractions where practical.

### NFR-08: Accessibility and usability
The web interface should support keyboard navigation, readable typography, responsive layout, loading/error states, and clear source attribution.

## Operational constraints

- The public app is anonymous in the initial release.
- Anonymous access must not mean unrestricted resource consumption.
- Ollama is local-development-only and is not part of the Azure deployment.
- The initial backend is a modular monolith; split services only when justified by scale, ownership, or deployment requirements.
- Use only book content that the project owner is permitted to process and expose.
