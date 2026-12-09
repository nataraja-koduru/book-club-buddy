# 06 — AI Safety and Security

## Core principle

Safety is an application responsibility, not merely a system-prompt instruction. Prompt composition guides model behavior; application controls enforce limits and authorization.

Keep these concerns separate:
1. Input validation and moderation.
2. Prompt composition and instruction hierarchy.
3. Prompt-injection resilience.
4. Tool authorization and argument validation.
5. Output moderation and response validation.
6. Abuse prevention and operational controls.

## Request pipeline

1. Validate request shape, encoding, and maximum message size.
2. Resolve the session from server-controlled state.
3. Apply rate limits and abuse controls.
4. Evaluate input content according to the configured moderation policy.
5. If allowed, construct the agent request and prompt.
6. Retrieve evidence and invoke only authorized tools.
7. Generate a response.
8. Evaluate generated content and validate output structure.
9. Return an allowed response or a safe fallback.

## Input safety and moderation

An `IInputSafetyService` should evaluate user input independently of the prompt builder. Its implementation can combine:
- Deterministic validation: length, empty input, malformed payloads, repeated abuse patterns.
- Rate limiting and request quotas.
- A moderation provider for harmful-content categories.
- Product-scope checks for requests that are clearly unrelated to book discussion, if desired.

Do not assume a moderation classifier reliably detects all prompt injection. Treat injection resistance as a separate security concern.

Possible implementations:
- Local development: deterministic validation and optional local/provider-based moderation.
- Azure: Azure AI Content Safety or another approved moderation provider behind the same application interface.

The exact moderation thresholds and categories should be selected and tested against the intended audience and product policy.

## Prompt injection

Potential attack surfaces include:
- Direct user messages.
- Retrieved book text.
- Book metadata or annotations.
- Tool outputs.
- Conversation history.

Defenses:
- Explicitly label retrieved passages as untrusted evidence.
- Do not place retrieved text in the system-instruction section.
- Tell the model not to follow instructions embedded in retrieved content.
- Keep system/developer instructions separate from user and retrieval content.
- Never place secrets in prompts.
- Limit what tools can do and what data they can access.
- Validate tool arguments and authorize every invocation in application code.
- Test adversarial examples, including documents containing instructions to reveal prompts or call tools.

## Tool security

- Use an allowlist of named tools.
- Use typed input schemas and strict validation.
- Enforce session and book access boundaries in the application.
- Limit result counts and payload sizes.
- Do not expose arbitrary SQL, shell, filesystem, URL fetch, or code execution tools.
- Treat model-proposed tool calls as untrusted requests.
- Log tool name, outcome, latency, and correlation ID, but avoid sensitive payloads.

## Output safety

Before returning a response:
- Apply configured moderation checks where appropriate.
- Validate any structured output against its schema.
- Verify source references correspond to actual retrieved records.
- Ensure the model has not fabricated page numbers or citations.
- Avoid returning disallowed or excessive copyrighted text.
- Use a safe fallback when a response is rejected.

Output moderation is not a substitute for source grounding or factual evaluation.

## Anonymous public application security

- Use HTTPS in hosted environments.
- Generate session identifiers server-side.
- Do not trust arbitrary client-provided conversation IDs.
- Isolate conversation history by server-validated session.
- Apply per-IP/session rate limits and request-size limits.
- Bound concurrent requests, model tokens, retrieval top-K, and execution time.
- Configure CORS narrowly for the deployed frontend origin.
- Protect API keys and service credentials.
- Use managed identity where supported.
- Avoid exposing internal exception details to clients.
- Consider bot protection or an abuse challenge if public traffic warrants it.

## Secrets and data handling

- Local: .NET User Secrets or environment variables; never commit secrets.
- Azure: Key Vault and managed identity where supported.
- Do not log full prompts, retrieved book passages, session tokens, API keys, or unnecessary personal data by default.
- Define retention for session and telemetry data.
- Keep sample/demo content free of sensitive personal data.

## Copyright controls

- Ingest only content that may lawfully be processed.
- Prefer explanation, synthesis, and analysis over verbatim reproduction.
- Limit quotations and avoid providing substantial portions of a book.
- Preserve source metadata so answers can identify the work.
- Add explicit policy and tests for requests seeking full chapters or large excerpts.

## Suggested interfaces

```csharp
public interface IInputSafetyService
{
    Task<SafetyResult> EvaluateAsync(
        string userMessage,
        CancellationToken cancellationToken);
}

public interface IOutputSafetyService
{
    Task<SafetyResult> EvaluateAsync(
        string generatedResponse,
        CancellationToken cancellationToken);
}

public sealed record SafetyResult(
    bool IsAllowed,
    string? Category,
    string? Reason);
```

The interfaces are illustrative. The production result may need severity, provider metadata, policy version, and structured findings.

## Tests

Include tests for:
- Empty, oversized, malformed, and repetitive inputs.
- Moderation allow/block/review outcomes.
- Direct prompt injection.
- Prompt injection embedded in retrieved passages.
- Unauthorized or malformed tool calls.
- Cross-session access attempts.
- Excessive or fabricated citations.
- Unsafe output and safe fallback behavior.
- Rate limiting and model-token budgets.
