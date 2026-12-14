# 04 — RAG and Knowledge Base

## Purpose

RAG connects user questions to the actual book content stored in the knowledge base. The model receives selected passages as context and uses them to produce a grounded answer.

RAG should be a separate module from agent orchestration. The agent decides when retrieval is useful; the RAG module performs ingestion and retrieval.

## Initial ingestion formats

The first implemented local pipeline supports TXT and Markdown (`.txt`, `.md`, and `.markdown`). PDF (including text-based PDFs; scanned PDFs require OCR) and EPUB remain future extraction work; do not infer page numbers from plain-text or Markdown files.

## Ingestion pipeline

1. **Register source:** assign a stable `book_id`, capture title, author, edition, source URI/path, content rights/usage notes, and ingestion version.
2. **Extract:** extract text and structural information such as chapter headings, sections, and page boundaries when available.
3. **Normalize:** clean encoding, whitespace, repeated headers/footers, and extraction artifacts while preserving meaningful structure.
4. **Segment:** identify chapters and sections before chunking.
5. **Chunk:** split text into retrieval-sized passages, preferably using structure-aware boundaries.
6. **Enrich metadata:** attach book, chapter, section, page range (if reliable), chunk index, and content hash.
7. **Embed:** generate a vector using the configured embedding provider.
8. **Index:** upsert vector and payload into the configured vector store.
9. **Validate:** inspect counts, sample chunks, embedding dimensions, and retrieval results.
10. **Report:** output a clear ingestion summary, warnings, and failures.

## Chunking strategy

Do not use a single fixed rule such as "one paragraph equals one chunk" for every book. Use structure-aware chunking:
- Preserve chapter and section boundaries as metadata.
- Combine very short adjacent paragraphs when they form one coherent idea.
- Split very long paragraphs at sentence boundaries where possible.
- Use a target token range and a modest overlap, then tune through retrieval evaluation.
- Avoid chunks that are so small they lose context or so large that they dilute semantic relevance.
- Preserve stable chunk identifiers and source offsets where practical.

A starting experiment could use approximately 400–800 tokens per chunk with 50–100 tokens of overlap. These are tuning starting points, not universal optimal values. Evaluate with actual questions and retrieved results.

## Metadata

Each chunk should carry enough metadata to:
- Identify the source book.
- Filter retrieval by selected book(s), author, genre, or book type.
- Display citations.
- Trace a chunk back to the original source.
- Detect re-ingestion and embedding-model changes.

Suggested fields:
- `book_id`
- `title`
- `author`
- `genre`
- `book_type` (`fiction` or `nonfiction`)
- `chapter_id`
- `chapter_title`
- `section_title`
- `page_start` / `page_end` when reliable
- `chunk_id`
- `chunk_index`
- `text`
- `content_hash`
- `source_document_id`
- `embedding_model`
- `embedding_version`
- optional fiction metadata such as character names, locations, or story arc tags when these can be reliably curated or extracted.

Avoid over-investing in inferred character or topic metadata before core retrieval works.

## Retrieval workflow

1. Normalize the question and determine book filters.
2. Generate a query embedding using the same embedding space used by the target collection/index.
3. Perform vector search with metadata filters.
4. Optionally combine keyword and vector search if evaluation shows a benefit.
5. Apply a relevance threshold and bounded top-K.
6. Optionally rerank candidates.
7. Return passages with source metadata and stable references.
8. Build a compact evidence context for the model.
9. Preserve source IDs so the answer can cite the retrieved passages.

## Embedding model changes

Vectors from different embedding models or incompatible dimensions must not be mixed in one vector space. Changing the embedding model generally requires:
- A new collection/index or a versioned vector field.
- Re-embedding the corpus.
- Re-running retrieval evaluation.
- Switching traffic only after validation.

Chat model changes do not normally require re-embedding the corpus.

## Ingestion idempotency and versioning

The local ingestion console uses deterministic chunk/point identities and a generation fingerprint based on source content, book metadata, chunking settings/version, and embedding model identity. It stages point batches in Qdrant's `book_chunks` collection and activates the generation only after all chunks have been written. Repeating an unchanged ingestion skips embedding and upsert work; changes produce a new generation and remove superseded points after commit.

Failures during embedding or staging remove the staged generation and retain the prior active generation when cleanup succeeds. Qdrant does not provide a transaction across activation and deletion: if the commit request fails, its outcome can be ambiguous, so retry ingestion to reconcile the deterministic generation. Do not treat this multi-operation workflow as a transactional swap.

The generation fingerprint encodes the source hash, metadata, chunking version/settings, and embedding model identity. Qdrant payloads also store the chunk content hash, generation ID/fingerprint/state, embedding model/version, and commit timestamp.

The current TXT/Markdown reader records no page locations because these formats do not provide dependable page positions. Markdown headings are parsed structurally; TXT recognizes conservative `Chapter`/`Part` headings and otherwise retains paragraph boundaries. The chunker uses a configurable word-based token estimate (default target 600, overlap 75); those values are starting points, not exact tokenizer counts.

When content or chunking rules change, replace the book generation rather than mixing stale chunks into the active set.

## Source reconciliation and manifests

Each ingest, dry-run, or reconciliation run writes a versioned JSON manifest before provider writes. It records source path/hash/size/decoded character count, metadata, chunking and embedding identity, expected chunk IDs and hashes, section metadata, and run status. It deliberately omits chunk text and vectors. Manifests default to `.bookclubbuddy/manifests` under the current working directory and are Git-ignored; configure another path with `Ingestion:DirectoryPath`.

Chunk source offsets are 0-based, end-exclusive UTF-16 code-unit offsets into the decoded source string (the UTF-8 BOM, if present, is excluded). Normalization retains a source-span map so CRLF conversion, whitespace cleanup, Markdown headings, and chunk overlap still point back to the source. `character_count` is the .NET string length of the normalized chunk text.

Run `reconcile <path> --book-id <id> --title <title> --author <author>` to compare expected chunks from the current disk file with all Qdrant points for the book. The default is read-only and exits with code 3 when drift is found. `--apply` stages repairs, removes unexpected points and stale generations, commits, then verifies the resulting set. Normal ingestion performs the same consistency check before returning `Unchanged`, so a matching fingerprint cannot hide missing or corrupt points. Reconciliation resolves the local embedding model identity but only generates vectors when repair is needed.

After each acknowledged Qdrant batch, structured debug events report each chunk's run/book/generation IDs, index, source range, character count, and content hash. `--verbose` enables those events; chunk text is never included.

## Local implementation and tests

`BookClubBuddy.Ingestion.Console` composes the reader, chunker, Ollama embedding adapter, manifest store, and Qdrant store without depending on the Agent or Web API. `--dry-run` reports file bytes, decoded characters, and each expected chunk without provider calls. RAG unit tests use fakes; Qdrant adapter tests use an isolated Testcontainers instance and fixed vectors. See [Local development](08-local-development.md) for setup and commands.

## Evaluation

Build a small evaluation set of realistic questions with expected source books or passages. Track:
- Recall@K / whether expected evidence appears.
- Relevance of retrieved chunks.
- Citation correctness.
- Answer faithfulness to retrieved evidence.
- "Insufficient evidence" behavior.
- Latency and token usage.

A useful demo should show both successful retrieval and an honest response when the knowledge base lacks the answer.

## Copyright and content rights

Only ingest content the project owner is permitted to process and use. Avoid returning large verbatim portions of copyrighted books. Prefer summaries, analysis, and brief quotations where appropriate. Make the source and edition clear when known.
