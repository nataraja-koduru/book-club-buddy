# 09 — Azure Deployment

## Objective

Deploy a low-cost, recruiter-accessible demo while keeping the architecture simple. Azure service selection, free quotas, regional availability, and pricing must be verified immediately before deployment because they change over time.

## Target cloud topology

- React frontend: Azure Static Web Apps (initial candidate).
- ASP.NET Core API: Azure Container Apps (initial candidate).
- Agent, RAG, application, and API modules: hosted together in the ASP.NET Core API process.
- Chat model: Azure OpenAI.
- Embeddings: Azure OpenAI embedding deployment.
- Vector store: Azure AI Search by default; Qdrant Cloud is an alternative.
- Optional source document storage: Azure Blob Storage.
- Optional relational persistence: managed relational database only if requirements justify it.
- Secrets: Azure Key Vault.
- Service-to-service access: managed identity where supported.
- Monitoring: Application Insights / Azure Monitor.

**No Ollama, self-hosted LLM, model-serving container, or GPU inference workload is deployed in Azure.**

## Cloud request flow

1. Browser loads the React application from Static Web Apps.
2. Browser calls the ASP.NET Core API hosted in Container Apps.
3. API performs validation, session checks, rate limiting, and input safety.
4. Agent orchestrator coordinates RAG and approved tools.
5. RAG retrieves passages from Azure AI Search or Qdrant Cloud.
6. Azure OpenAI generates the response and embeddings as configured.
7. Output safety and citation validation run.
8. API returns the answer and sources.

## Provider configuration

Illustrative Azure profile:

```json
{
  "AI": {
    "ChatProvider": "AzureOpenAI",
    "EmbeddingProvider": "AzureOpenAI"
  },
  "VectorStore": {
    "Provider": "AzureAISearch"
  }
}
```

The actual Azure OpenAI endpoint, deployment names, API version, authentication, and Azure AI Search endpoint/index settings belong in secure configuration. Prefer managed identity where the relevant service and SDK support it.

If Qdrant Cloud is selected, set the vector-store provider to the Qdrant adapter and configure its managed endpoint and secret securely. Qdrant Cloud is an external managed service option; it is not an Azure-hosted LLM.

## Environment separation

Keep separate configuration profiles:
- `Development`: Ollama + local Qdrant.
- `Production` / `Azure`: Azure OpenAI + Azure AI Search or Qdrant Cloud.

Add startup validation so the Azure deployment rejects an Ollama provider selection. This prevents accidental attempts to call a developer-local endpoint from a cloud-hosted process.

## Security checklist

- HTTPS end-to-end.
- Managed identity for supported Azure service access.
- Secrets stored in Key Vault or platform-managed secret configuration.
- Restrict CORS to the deployed frontend.
- Apply API rate limits and resource budgets.
- Avoid exposing Qdrant or search services directly to anonymous browsers.
- Restrict network access where supported.
- Use separate development and production resources.
- Configure safe logging and telemetry redaction.
- Ensure the anonymous application cannot access ingestion/admin endpoints.

## Cost controls

- Verify current pricing, free tiers, quotas, and regional availability.
- Use consumption-oriented hosting where suitable.
- Set model token limits and request quotas.
- Limit anonymous session duration and request frequency.
- Use small curated content collections for the demo.
- Avoid always-on resources that are not needed.
- Configure telemetry sampling and retention.
- Monitor spend and configure budget alerts.

Do not assume that a service is free simply because it has a free tier or trial credit. Validate the actual expected cost for the selected region and usage.

## CI/CD

Use GitHub Actions to:
1. Restore and build .NET projects.
2. Install frontend dependencies and build React.
3. Run unit and integration tests.
4. Build/publish the API artifact or container.
5. Deploy frontend and API using securely configured deployment credentials or federated identity.
6. Run post-deployment health checks.

Do not put secrets in workflow YAML or repository variables unless they are protected secret values. Prefer workload identity federation where supported.

## Deployment sequence

1. Provision the model and vector-search resources.
2. Configure identity and secret access.
3. Deploy the API.
4. Verify health, model access, embedding generation, and retrieval.
5. Deploy the frontend.
6. Verify anonymous session isolation, rate limits, safety, and telemetry.
7. Run the evaluation smoke suite.
