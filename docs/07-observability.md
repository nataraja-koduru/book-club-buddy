# 07 — Observability and Evaluation

## Goals

Make it possible to understand:
- What happened during a user request.
- Which tools and retrieval operations ran.
- Where latency and failures occurred.
- How much model usage a request consumed.
- Whether retrieval and answer quality are improving.

## Instrumentation

Use OpenTelemetry-compatible instrumentation and structured logs. Add correlation/trace identifiers across:
- HTTP request.
- Input safety.
- Agent orchestration.
- Tool invocation.
- Query embedding.
- Vector search.
- Chat model call.
- Output safety.
- Response serialization.

For ingestion, trace:
- Source extraction.
- Normalization.
- Chunking.
- Embedding batches.
- Vector upserts.
- Validation.

## Useful metrics

### API and application
- Request count and latency.
- HTTP error rate.
- Rate-limit rejections.
- Active/concurrent requests.
- Session creation and expiry counts.

### Agent and model
- End-to-end agent latency.
- Chat model latency and failure rate.
- Prompt/completion token counts where provider returns them.
- Tool invocation count, latency, and failure rate.
- Timeout and cancellation counts.

### RAG
- Retrieval latency.
- Number of retrieved passages.
- Relevance/score distributions where meaningful.
- Empty-result rate.
- Retrieval failures.
- Index/collection version and embedding model.

### Safety
- Input moderation outcomes by category/severity.
- Output moderation outcomes.
- Tool authorization denials.
- Prompt-injection test/evaluation outcomes.
- Rate-limit and abuse events.

### Ingestion
- Books and chunks processed.
- Extraction failures.
- Embedding/upsert failures.
- Duration and throughput.
- Duplicate/skipped chunks.
- Ingestion version.

## Logging policy

Use structured events and correlation IDs. Avoid logging:
- API keys or access tokens.
- Full user prompts by default.
- Full retrieved book passages.
- Full model responses by default.
- Session tokens or unnecessary personal data.

For debugging, use opt-in, short-retention diagnostic sampling with redaction and access controls.

## Azure monitoring

Use Application Insights / Azure Monitor as the initial Azure telemetry destination. Configure sampling and retention with cost in mind. Use Key Vault for secrets and managed identity where supported.

## Evaluation strategy

Create a repeatable evaluation dataset:
- Questions with expected book IDs and expected evidence.
- Questions requiring cross-book retrieval.
- Questions where the knowledge base does not contain the answer.
- Ambiguous questions.
- Adversarial prompt-injection examples.
- Safety and copyright-policy examples.

Track:
- Retrieval recall at K.
- Source/citation correctness.
- Answer faithfulness to retrieved evidence.
- Answer usefulness and clarity.
- Correct abstention when evidence is insufficient.
- Safety false positives and false negatives.
- Latency and token/cost proxies.

Keep evaluation separate from ordinary unit tests. A change to the embedding model, chunking, prompt, or retrieval strategy should trigger relevant evaluations.
