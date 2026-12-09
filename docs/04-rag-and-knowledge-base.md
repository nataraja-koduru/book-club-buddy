# 04 — RAG and Knowledge Base

## Purpose

RAG connects user questions to the actual book content stored in the knowledge base. The model receives selected passages as context and uses them to produce a grounded answer.

RAG should be a separate module from agent orchestration. The agent decides when retrieval is useful; the RAG module performs ingestion and retrieval.

## Initial ingestion formats

Start with:
- PDF (including text-based PDFs; scanned PDFs require OCR).
- TXT.
- Markdown.

Add EPUB after the basic pipeline is stable and after validating parser behavior and licensing considerations.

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

Use deterministic IDs or a stable mapping based on `book_id`, content version, and chunk identity. Track:
- Source content hash.
- Extraction/chunking version.
- Embedding model and version.
- Ingestion timestamp and status.

When content or chunking rules change, determine whether affected chunks should be deleted and rebuilt. Avoid leaving stale chunks in the index.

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
