# 12 — Low-Level Design: Local Book Ingestion

## Scope

This design covers the first locally runnable ingestion vertical slice for TXT and Markdown source files. It uses the existing solution projects, Ollama on the developer machine for embeddings, and Qdrant's `book_chunks` collection. It does not involve the Agent, API, or a relational database.

The design follows the repository boundaries:

```text
BookClubBuddy.Ingestion.Console
  -> BookClubBuddy.RAG
       -> BookClubBuddy.Application
            -> BookClubBuddy.Domain
  -> BookClubBuddy.Infrastructure
       -> BookClubBuddy.Application
       -> BookClubBuddy.Domain
```

`BookClubBuddy.RAG` owns ingestion behavior; Infrastructure implements its ports. The console is a composition root and does not contain parsing, chunking, embedding, or persistence logic.

## Class-to-project mapping

| Project | Main classes/contracts | Responsibility |
|---|---|---|
| `src/Backend/BookClubBuddy.Domain` | `BookMetadata`, `BookDocument`, `DocumentSection`, `BookChunk`, `BookType` | Provider-independent metadata and content values. A `BookChunk` contains its book metadata, stable chunk ID/index, text/hash, and optional section/page location. |
| `src/Backend/BookClubBuddy.Application` | `IngestBookRequest`, `IngestBookResult`, `IngestStatus`, `IIngestBook`, `IBookDocumentReader`, `IChunker`, `ChunkingOptions`, `IEmbeddingGenerator`, `EmbeddingModelIdentity`, `GeneratedEmbedding`, `IBookChunkStore` | Input/output contracts and ports used by the ingestion workflow. No Qdrant or Ollama SDK types cross these interfaces. |
| `src/Backend/BookClubBuddy.RAG` | `BookIngestionService`, `TextBookDocumentReader`, `TextNormalizer`, `StructureAwareChunker`, `IngestionFingerprint` | Read and normalize text, retain source structure, create deterministic chunks, calculate generation identity, and coordinate embedding/storage lifecycle. |
| `src/Backend/BookClubBuddy.Infrastructure` | `OllamaEmbeddingGenerator`, `QdrantBookChunkStore`, `OllamaOptions`, `QdrantOptions`, `IngestionInfrastructureExtensions` | OllamaSharp/Qdrant.Client adapters, local service settings, collection validation, vector/payload mapping, and provider registration. |
| `src/Console/BookClubBuddy.Ingestion.Console` | `Program`, `IngestCommand` | Generic Host setup, CLI parsing and validation, request invocation, structured progress/result output, cancellation, and process exit code. |
| `tests/BookClubBuddy.RAG.Tests` | Reader/chunker/service unit tests | Fast tests using temporary files and fake application ports; no Ollama or Qdrant required. |
| `tests/BookClubBuddy.Infrastructure.Tests` | Qdrant adapter integration tests | Tests against an isolated Testcontainers Qdrant instance, with deterministic fake embeddings. |

### Domain values

- `BookMetadata`: required `BookId`, `Title`, and `Author`; optional `Genre` and `BookType` (`Fiction` or `Nonfiction`).
- `BookDocument`: metadata, source path, source-content SHA-256, and ordered `DocumentSection` values.
- `DocumentSection`: text plus optional chapter ID/title, section title, and page range. TXT/Markdown readers do not infer pages.
- `BookChunk`: book metadata, stable ID/index, normalized text, per-chunk content hash, and optional section/page location.
- Ollama model identity/version is attached to the Qdrant payload at write time, not embedded in domain types.

## Application contracts

The following signatures are representative and may be refined to fit the current SDK APIs while preserving the responsibilities and dependency directions:

```csharp
public interface IIngestBook
{
    Task<IngestBookResult> ExecuteAsync(
        IngestBookRequest request,
        CancellationToken cancellationToken);
}

public interface IBookDocumentReader
{
    Task<BookDocument> ReadAsync(
        string path,
        BookMetadata metadata,
        CancellationToken cancellationToken);
}

public interface IChunker
{
    IReadOnlyList<BookChunk> Chunk(
        BookDocument document,
        ChunkingOptions options,
        CancellationToken cancellationToken);
}

public interface IEmbeddingGenerator
{
    Task<EmbeddingModelIdentity> GetModelIdentityAsync(
        CancellationToken cancellationToken);

    Task<GeneratedEmbedding> GenerateAsync(
        string text,
        CancellationToken cancellationToken);
}

public interface IBookChunkStore
{
    Task<string?> GetActiveGenerationFingerprintAsync(
        string bookId,
        CancellationToken cancellationToken);

    Task StageBatchAsync(
        string bookId,
        string generationId,
        string generationFingerprint,
        IReadOnlyList<EmbeddedBookChunk> batch,
        CancellationToken cancellationToken);

    Task CommitGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken);

    Task AbandonGenerationAsync(
        string bookId,
        string generationId,
        CancellationToken cancellationToken);
}
```

`IngestBookRequest` carries the source path, metadata, and dry-run flag. `IngestBookResult` reports outcome (dry run, unchanged, or ingested), chunk counts, generation ID, and elapsed time. `GeneratedEmbedding` carries the vector and embedding model/version. `EmbeddedBookChunk` combines a `BookChunk` and its generated embedding for storage. The production implementation uses bounded batches and sequential embedding calls by default to avoid saturating a developer laptop.

`IngestBookResult` should not contain source text or vectors. The console displays summaries, not document contents.

The implementation uses project-local package references: Markdig 1.6.0 in RAG; OllamaSharp 5.5.2, Qdrant.Client 1.20.0, and Microsoft.Extensions.Options.ConfigurationExtensions 11.0.1 in Infrastructure; Microsoft.Extensions.Hosting 11.0.1 and System.CommandLine 3.0.1 in the ingestion console. Tests use Microsoft.NET.Test.Sdk 18.13.0 and MSTest 4.5.3; infrastructure integration tests additionally use Testcontainers.Qdrant 4.17.0. All projects retain the solution's `net11.0` target.

## TXT/Markdown extraction and chunking

`TextBookDocumentReader` supports `.txt`, `.md`, and `.markdown` (case-insensitive) in this phase. It reads asynchronously with UTF-8/BOM handling and rejects empty/unsupported files. `TextNormalizer` normalizes line endings and trailing whitespace while preserving blank-line paragraph boundaries and Markdown source text.

For Markdown, Markdig identifies heading blocks and levels. Headings inside fenced code blocks are not treated as structure. Heading level 1 establishes the chapter context; other heading levels update section context without losing the parent chapter. For TXT, conservative `Chapter`/`Part` patterns identify structure; otherwise the reader uses blank-line-separated paragraphs.

`StructureAwareChunker` combines short adjacent paragraphs within the same section, splits long paragraphs on sentence/word boundaries, and adds a modest overlap without crossing section boundaries. It starts with approximately 600 estimated tokens and 75 estimated overlap tokens. A documented word-based estimate is used until a tokenizer appropriate to the selected embedding model is justified; these are not claimed to be exact model token counts.

Chunk identity:

- `ChunkId` is stable for the book and chunk position within one normalized generation.
- `ContentHash` is SHA-256 over normalized chunk text.
- `GenerationFingerprint` incorporates source content, book metadata, chunking version/settings, and configured embedding model/version.
- Qdrant point IDs are deterministic for the book, generation, and chunk, allowing safe retry of a partial staging operation without duplicate points.

## Ollama embedding adapter

`OllamaEmbeddingGenerator` implements the Application `IEmbeddingGenerator` port using OllamaSharp. It is registered only in the local ingestion composition root. The configured base URL defaults to `http://localhost:11434`; the embedding model has a sample local default in `appsettings.json` and can be overridden with configuration/environment.

The adapter:

- Calls the selected local embedding model asynchronously and propagates cancellation.
- Uses a bounded request timeout and sequential request concurrency by default.
- Rejects empty vectors and exposes actual vector dimension for collection setup/validation.
- Supplies model name and available tag/digest as embedding metadata.
- Does not log input text or credentials.

Ollama remains local-developer-only. This console does not create, deploy, or configure a cloud model server.

## Qdrant adapter and generation lifecycle

`QdrantBookChunkStore` implements the Application `IBookChunkStore` port. It uses the Qdrant gRPC endpoint, creates the configured collection when absent, and validates existing vector dimensions against generated vectors. The default collection is exactly `book_chunks`; cosine distance is the initial metric.

Each Qdrant point contains one vector and a payload with:

```text
book_id, title, author, genre, book_type,
chapter_id, chapter_title, section_title, page_start, page_end,
chunk_id, chunk_index, text, content_hash,
embedding_model, embedding_version,
generation_id, generation_fingerprint, generation_state
```

Optional source metadata is omitted or stored as null consistently; page data is not fabricated. `generation_state` distinguishes staged points from a fully committed generation. Payload indexes should be added for `book_id` and later metadata filters when retrieval is implemented.

Lifecycle:

1. RAG calculates the fingerprint and asks the store for the current committed fingerprint.
2. If unchanged, the service calls commit for the existing generation, which removes superseded generations, then returns `Unchanged`.
3. Otherwise RAG generates embeddings and writes deterministic points in bounded batches with staged state.
4. After every batch succeeds, the store marks the new generation committed and removes superseded points for that book.
5. On embedding/write failure or cancellation before commit starts, RAG asks the store to delete staged points using a cleanup token independent of the cancelled request. The prior active generation remains available when cleanup succeeds.
6. A commit request can partially succeed (for example, activation succeeds and superseded-point deletion fails). The service does not abandon the generation after a commit attempt because its outcome is ambiguous; retrying the same deterministic generation completes or reconciles the operation.
7. Cleanup errors are surfaced (or combined with the original operation error); they are never reported as a successful ingestion.

Qdrant does not provide a multi-operation transaction spanning all batch writes and cleanup. The implementation therefore makes staging idempotent, commits only after all points have been written, and can reconcile superseded generations on retry. It must not claim a cross-operation atomic swap.

## Console, configuration, and error behavior

`Program` creates a Generic Host with DI, configuration, and `ILogger<T>`. It must not pass ingestion arguments to the Host's default command-line configuration provider; System.CommandLine owns application CLI parsing.

`IngestCommand` accepts:

```text
ingest <path> --book-id <id> --title <title> --author <author>
              [--genre <genre>] [--book-type fiction|nonfiction] [--dry-run]
```

`--dry-run` reads, normalizes, and chunks, then reports chunk counts without making provider requests. `--help` is available at the root and command level. Explicit metadata validation errors return exit code 2; provider or incomplete ingestion failures return 1; success/unchanged/dry-run return zero; Ctrl+C returns 130. Cancellation before commit cleans staged data with a non-cancelled cleanup token.

Configuration:

| Setting | Required/default | Purpose |
|---|---|---|
| `Ollama:BaseUrl` | default `http://localhost:11434` | Local Ollama endpoint. |
| `Ollama:EmbeddingModel` | sample default `nomic-embed-text`; validated non-empty | Installed embedding model selected for the laptop. |
| `Ollama:TimeoutSeconds` | default 120; must be positive | Prevent a stalled provider call from hanging ingestion. |
| `Qdrant:Endpoint` | default `http://localhost:6334`; must be absolute | Local Qdrant gRPC endpoint. |
| `Qdrant:CollectionName` | default `book_chunks`; validated non-empty | Production collection name. |
| `Ingestion:TargetTokens` | default 600; must be positive | Approximate chunk target. |
| `Ingestion:OverlapTokens` | default 75; non-negative and less than target | Approximate within-section overlap. |
| `Ingestion:UpsertBatchSize` | default 16; must be positive | Limit Qdrant write batch size and memory. |

Settings bind to typed options and are validated before provider calls. Use environment-variable overrides such as `Ollama__EmbeddingModel`; no endpoint secrets or machine-specific paths are committed.

## Main interaction flows

See [the class diagram](diagrams/ingestion-class-diagram.mmd) and [the interaction diagram](diagrams/ingestion-interaction-diagram.mmd).

Normal flow:

```text
Operator -> IngestCommand -> IIngestBook/BookIngestionService
  -> IBookDocumentReader/TextBookDocumentReader
  -> TextNormalizer -> IChunker/StructureAwareChunker
  -> IBookChunkStore.GetActiveGenerationFingerprintAsync
  -> IEmbeddingGenerator/OllamaEmbeddingGenerator
  -> IBookChunkStore.StageBatchAsync/QdrantBookChunkStore
  -> IBookChunkStore.CommitGenerationAsync
  -> IngestCommand reports result
```

Unchanged flow stops before embedding and returns a no-op result. Failure/cancellation after staging invokes `AbandonGenerationAsync`; failure must be visible to the caller, with the old committed data retained whenever cleanup itself succeeds.

## Test boundaries

- `BookClubBuddy.RAG.Tests`: use temporary TXT/Markdown fixtures and hand-written fake ports. Verify heading/paragraph structure, normalization, overlap, deterministic IDs/hashes, dry run, unchanged fingerprint, staged batch order, cancellation, failure cleanup, and metadata propagation.
- `BookClubBuddy.Infrastructure.Tests`: use `Testcontainers.Qdrant` for collection setup/dimension mismatch, payload mapping, deterministic upsert, commit cleanup, and abandon behavior. Use fixed vectors rather than Ollama to keep integration deterministic and local-model independent.
- Ollama adapter tests use a controlled HTTP handler if practical; the separately documented smoke test uses a running local Ollama model and Qdrant.

## Documentation and implementation follow-through

The root README and `docs/04-rag-and-knowledge-base.md`, `docs/05-data-storage-design.md`, `docs/08-local-development.md`, `docs/10-implementation-roadmap.md`, `docs/diagrams/ingestion-workflow.mmd`, and `docs/11-architecture-decisions.md` document the implemented local workflow and its limitations.
