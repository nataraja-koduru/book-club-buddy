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
| `src/Backend/BookClubBuddy.Domain` | `BookMetadata`, `BookDocument`, `DocumentSection`, `BookChunk`, `SourceCharacterSpan`, `BookType` | Provider-independent metadata/content values, source file statistics, source-character maps, and chunk offsets. |
| `src/Backend/BookClubBuddy.Application` | Ingest/reconcile requests and results, `IngestionManifest`, `IngestionChunkManifestEntry`, `BookReconciliationReport`, `IIngestionManifestStore`, `IBookChunkStore`, reader/chunker/embedding ports | Contracts and expected/actual state records. No Qdrant or Ollama SDK types cross these interfaces. |
| `src/Backend/BookClubBuddy.RAG` | `BookIngestionService`, `BookChunkReconciler`, `TextBookDocumentReader`, `TextNormalizer`, `StructureAwareChunker`, `IngestionFingerprint` | Preserve source spans, create expected chunk state, reconcile Qdrant metadata, coordinate repair, and maintain per-run manifest status. |
| `src/Backend/BookClubBuddy.Infrastructure` | `OllamaEmbeddingGenerator`, `QdrantBookChunkStore`, `FileIngestionManifestStore`, typed options and DI registration | Ollama/Qdrant adapters, paginated point reads, point deletion, manifest JSON persistence, and provider registration. |
| `src/Console/BookClubBuddy.Ingestion.Console` | `Program`, `IngestCommand`, `ReconcileCommand` | CLI composition, validation, dry-run chunk listing, reconciliation reports, structured progress, cancellation, and exit codes. |
| `tests/BookClubBuddy.RAG.Tests` | Reader/chunker/reconciler/service unit tests | Temporary files and fake application ports; no Ollama or Qdrant required. |
| `tests/BookClubBuddy.Infrastructure.Tests` | Manifest writer and Qdrant adapter tests | Manifest file tests plus isolated Testcontainers Qdrant tests with deterministic vectors. |

### Domain values

- `BookMetadata`: required `BookId`, `Title`, and `Author`; optional `Genre` and `BookType` (`Fiction` or `Nonfiction`).
- `BookDocument`: metadata, source path/hash, source file byte size, decoded character count, and ordered `DocumentSection` values.
- `DocumentSection`: normalized text, optional source-character spans, chapter/section metadata, and optional page range. TXT/Markdown readers do not infer pages.
- `BookChunk`: book metadata, stable ID/index, normalized text/hash, source start/end offsets, and optional section/page location.
- `SourceCharacterSpan`: decoded-source offsets for one normalized UTF-16 code unit.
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
    Task<IReadOnlyList<StoredBookChunk>> GetBookChunksAsync(
        string bookId,
        CancellationToken cancellationToken);

    Task<string?> GetActiveGenerationFingerprintAsync(
        string bookId,
        CancellationToken cancellationToken);

    Task DeleteUnexpectedPointsAsync(
        string bookId,
        string generationId,
        IReadOnlyList<string> expectedChunkIds,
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

public interface IIngestionManifestStore
{
    Task<string> SaveAsync(IngestionManifest manifest, CancellationToken cancellationToken);
}
```

`IngestBookRequest` carries source path, metadata, dry-run, and verbose flags. `ReconcileBookRequest` adds an explicit `Apply` flag; reconciliation otherwise remains read-only. `IngestBookResult` includes source statistics, expected chunk summaries, manifest path, and an optional reconciliation report. `GeneratedEmbedding` carries the vector and embedding model/version. `EmbeddedBookChunk` combines a `BookChunk` and its generated embedding for storage. The production implementation uses bounded batches and sequential embedding calls by default to avoid saturating a developer laptop.

`IngestBookResult` and manifests contain no source text or vectors. A manifest records schema/run IDs and timestamps, status, book/source metadata and hash/size, chunking/model identity, generation fingerprint, expected chunk IDs/indexes/hashes/source ranges/character counts/section metadata, and reconciliation summary. It never contains chunk text.

The implementation uses project-local package references: Markdig 1.6.0 in RAG; OllamaSharp 5.5.2, Qdrant.Client 1.20.0, and Microsoft.Extensions.Options.ConfigurationExtensions 11.0.1 in Infrastructure; Microsoft.Extensions.Hosting 11.0.1 and System.CommandLine 3.0.1 in the ingestion console. Tests use Microsoft.NET.Test.Sdk 18.13.0 and MSTest 4.5.3; infrastructure integration tests additionally use Testcontainers.Qdrant 4.17.0. All projects retain the solution's `net11.0` target.

## TXT/Markdown extraction and chunking

`TextBookDocumentReader` supports `.txt`, `.md`, and `.markdown` (case-insensitive) in this phase. It reads asynchronously with UTF-8/BOM handling and rejects empty/unsupported files. `TextNormalizer` normalizes line endings and trailing whitespace while preserving blank-line paragraph boundaries and maps each normalized character back to its source span.

For Markdown, Markdig identifies heading blocks and levels. Headings inside fenced code blocks are not treated as structure. Heading level 1 establishes the chapter context; other heading levels update section context without losing the parent chapter. For TXT, conservative `Chapter`/`Part` patterns identify structure; otherwise the reader uses blank-line-separated paragraphs. Section character spans are sliced from the normalization map so later chunk offsets identify the original decoded file.

`StructureAwareChunker` combines short adjacent paragraphs within the same section, splits long paragraphs on sentence/word boundaries, and adds a modest overlap without crossing section boundaries. Each chunk's `source_start` is the first included source token's offset and `source_end` is the last token's exclusive offset; overlap therefore produces overlapping ranges. Offsets are 0-based, end-exclusive UTF-16 code-unit positions in the decoded source string, excluding a UTF-8 BOM. `character_count` is `chunk.Text.Length`. The chunker starts with approximately 600 estimated tokens and 75 estimated overlap tokens. These are not exact model token counts.

Chunk identity:

- `ChunkId` is stable for the book and chunk position within one normalized generation.
- `ContentHash` is SHA-256 over normalized chunk text.
- `GenerationFingerprint` incorporates source content, book metadata, chunking version/settings, and configured embedding model/version. The source-span payload change increments the chunker version.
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
chunk_id, chunk_index, source_start, source_end, character_count, text, content_hash,
embedding_model, embedding_version,
generation_id, generation_fingerprint, generation_state
```

Optional source metadata is omitted or stored as null consistently; page data is not fabricated. `generation_state` distinguishes staged points from a fully committed generation. Payload indexes should be added for `book_id` and later metadata filters when retrieval is implemented.

Lifecycle:

1. RAG reads the source, chunks it, and saves an initial run manifest, then updates it with the complete expected chunk set before provider writes.
2. RAG resolves model identity and generation fingerprint and paginates all stored points for the book.
3. `BookChunkReconciler` compares active current-generation points with expected IDs, hashes, source spans, metadata, and embedding identity. It also reports staged and stale-generation points.
4. An unchanged and complete set is committed idempotently and returns `Unchanged`; ordinary ingestion repairs detected drift automatically. A dedicated reconciliation request only reports drift unless `Apply` is set.
5. Repairs embed missing/mismatched chunks, stage bounded batches, then activate the generation and remove unexpected points/stale generations. The service re-reads Qdrant and verifies the exact expected set before success.
6. After each acknowledged batch, structured debug events log one record per staged chunk with run/book/generation ID, index, source range, character count, and hash. No chunk text is logged.
7. Failures before commit attempt abandon staged points using a cleanup token independent of request cancellation. Commit outcomes remain ambiguous across Qdrant operations; the manifest records run status and a subsequent reconcile can finish cleanup.
8. Every completed/failed/cancelled run updates its local JSON manifest using atomic temporary-file replacement. A process crash leaves a `Started` manifest with the expected state already captured.

Qdrant does not provide a multi-operation transaction spanning all batch writes and cleanup. The implementation therefore makes staging idempotent, commits only after all points have been written, verifies after commit, and can reconcile superseded generations on retry. It must not claim a cross-operation atomic swap.

## Console, configuration, and error behavior

`Program` creates a Generic Host with DI, configuration, and `ILogger<T>`. It must not pass ingestion arguments to the Host's default command-line configuration provider; System.CommandLine owns application CLI parsing.

`IngestCommand` accepts:

```text
ingest <path> --book-id <id> --title <title> --author <author>
              [--genre <genre>] [--book-type fiction|nonfiction] [--dry-run] [--verbose]

reconcile <path> --book-id <id> --title <title> --author <author>
                 [--genre <genre>] [--book-type fiction|nonfiction] [--apply] [--verbose]
```

`--dry-run` reads, normalizes, and chunks, writes a manifest, and reports file size, decoded character count, and each chunk's header without provider requests. Reconciliation resolves model identity, reads Qdrant, and reports the expected/actual difference; `--apply` opts into repairing it. Drift in report-only mode returns exit code 3. Explicit metadata validation errors return exit code 2; provider or incomplete ingestion failures return 1; success/unchanged/dry-run/repair return zero; Ctrl+C returns 130. Cancellation before commit cleans staged data with a non-cancelled cleanup token.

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
| `Ingestion:DirectoryPath` | default `.bookclubbuddy/manifests` | Local directory for per-run manifests, relative to the process working directory unless absolute. |

Settings bind to typed options and are validated before provider calls. Use environment-variable overrides such as `Ollama__EmbeddingModel`; no endpoint secrets or machine-specific paths are committed.

## Main interaction flows

See [the class diagram](diagrams/ingestion-class-diagram.mmd) and [the interaction diagram](diagrams/ingestion-interaction-diagram.mmd).

Normal ingestion flow:

```text
Operator -> IngestCommand -> IIngestBook/BookIngestionService
  -> IBookDocumentReader/TextBookDocumentReader
  -> TextNormalizer -> IChunker/StructureAwareChunker
  -> IIngestionManifestStore.SaveAsync(expected state)
  -> IBookChunkStore.GetBookChunksAsync
  -> BookChunkReconciler.Compare
  -> IEmbeddingGenerator/OllamaEmbeddingGenerator
  -> IBookChunkStore.StageBatchAsync/QdrantBookChunkStore
  -> IBookChunkStore.CommitGenerationAsync
  -> IngestCommand reports result
```

Read-only reconciliation returns the full difference report without embedding or mutation. Repair and normal ingestion stage only missing/mismatched chunks when the fingerprint is unchanged, clean unexpected points and stale generations, then verify the exact set. Failures remain visible and update the run manifest; chunk-level debug logs are emitted after successful Qdrant batch writes.

## Test boundaries

- `BookClubBuddy.RAG.Tests`: use temporary TXT/Markdown fixtures and fake ports. Verify source offsets across CRLF/Unicode/headings, chunk spans/overlap, expected-state comparisons, dry run manifests, unchanged verification, missing-point repair, staged batch order, cancellation, and failure cleanup.
- `BookClubBuddy.Infrastructure.Tests`: verify atomic manifest output/no text storage; use `Testcontainers.Qdrant` for paginated point listing, source payload mapping, deterministic upsert, commit cleanup, unexpected-point deletion, and abandon behavior. Use fixed vectors rather than Ollama.
- Ollama adapter tests use a controlled HTTP handler if practical; the separately documented smoke test uses a running local Ollama model and Qdrant.

## Documentation and implementation follow-through

The root README and `docs/04-rag-and-knowledge-base.md`, `docs/05-data-storage-design.md`, `docs/08-local-development.md`, `docs/10-implementation-roadmap.md`, `docs/diagrams/ingestion-workflow.mmd`, and `docs/11-architecture-decisions.md` document the implemented local workflow and its limitations.
