# 00 — Project Overview

## Vision

Book Club Buddy is an agentic chat application that helps people explore, understand, compare, and discuss books in a curated internal knowledge base containing fiction and non-fiction titles.

A visitor should be able to ask natural-language questions such as:
- What are the central themes of this book?
- Explain the motivations of a particular character.
- Compare the treatment of leadership in two books.
- What discussion questions would work for a book club?
- Which books in the collection explore a similar idea?

The application uses retrieval-augmented generation (RAG) so answers can be grounded in the ingested collection rather than relying only on the model's pretrained knowledge.

## Product surfaces

### Public web application

- React + TypeScript user interface.
- Anonymous access; no account is required for the initial demo.
- Users can select or discover books and hold a conversational discussion.
- Answers should identify the book or passages used as supporting sources.
- Sessions should be isolated and protected from client-side identifier tampering.

### Ingestion console application

A .NET console application used by the project owner to ingest books into the knowledge base. It should support validation, extraction, chunking, embedding, indexing, and reporting.

### Chat console application

A .NET console application used during early development to exercise the same application and agent services without waiting for the web UI. It is a development and diagnostic surface, not a separate implementation of the business logic.

## Portfolio objectives

Demonstrate:
1. Modern .NET architecture and dependency injection.
2. RAG ingestion and retrieval over long-form documents.
3. Vector database design and metadata filtering.
4. Agent orchestration with controlled tools.
5. Model and vector-store provider abstraction.
6. AI safety and prompt-injection defenses.
7. Observability and evaluation.
8. Local development and Azure deployment.
9. A clear, usable, engaging product experience.

## Scope for the first demonstrable release

### In scope

- Ingest a small curated set of books or permitted sample texts.
- Support PDF, TXT, and Markdown initially; add EPUB only after the core pipeline works and licensing/format handling is clear.
- Preserve book, chapter/section, page (when available), and chunk metadata.
- Semantic retrieval with metadata filters.
- Single-agent orchestration with a small set of explicit tools.
- Multi-turn conversation context.
- Source attribution in answers.
- Input/output safety checks and tool authorization.
- Anonymous web sessions, basic rate limits, and operational telemetry.
- Local laptop deployment and a low-cost Azure demo deployment.

### Not initially in scope

- Multi-agent autonomous collaboration.
- User accounts, subscriptions, social features, or persistent public profiles.
- Arbitrary user file uploads.
- Full-text reproduction of copyrighted books.
- Unrestricted browsing or general-purpose web research.
- Separate microservices for the API, agent, and RAG components.
- Self-hosted LLM inference in Azure.

## Primary user journeys

1. Visitor opens the application and chooses a book.
2. Visitor asks a question about the selected book.
3. The agent determines whether retrieval or a specialized tool is needed.
4. RAG retrieves relevant passages and metadata.
5. The model generates an answer grounded in the retrieved material.
6. The UI displays the answer with source references.
7. Visitor asks a follow-up; the conversation context is used without losing source grounding.

## Success criteria

- Ingestion is repeatable and produces inspectable chunk records.
- Relevant questions retrieve appropriate passages.
- Answers distinguish retrieved evidence from general explanation.
- Source references are traceable to the indexed book and location metadata.
- Unsafe or abusive requests are handled according to the safety policy.
- Tool calls are constrained and independently authorized by application code.
- The system can run locally with Ollama + Qdrant and in Azure with Azure OpenAI + the selected cloud vector store.
- The demo can be deployed from the Git repository using documented steps.
