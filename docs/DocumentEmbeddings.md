# Document embeddings

Completed, persisted chunk sets now feed a separate embedding BackgroundService in
the existing API. The processor reads chunk text and metadata from SQL using the
same contract for every format. Markdown supplies chunk sets today. Internal
retrieval uses vectors from eligible sets with completion receipts.
[Internal document retrieval](AI.md#7-internal-document-retrieval)

## Prerequisites and activation

The existing runtime stays .NET 10, EF Core SQL Server 10.0.10 and transitive
Microsoft.Data.SqlClient 6.1.1. Native EF mapping uses `SqlVector<float>` only in
Knowledge persistence, with a required `vector(1536)` column. Use Azure SQL Database
with native vector support or SQL Server 2025 (17.x). SQL Server 2019/2022 LocalDB
cannot apply this migration. No JSON-only production vector fallback is provided.
See [EF SQL Server vector support](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/vector-search).

### Hosted rollout

Bicep defaults to Azure OpenAI in West Europe with EU Data Zone Standard and
`NoAutoUpgrade`. The GitHub workflow accepts model and version variables, which
default to `text-embedding-3-small` and `1`. Bicep derives
`text-embedding-3-small-v1` from those values and supports an explicit alias for
an existing deployment. It sets the App Service endpoint, resource ID, deployment
alias and worker limits, and grants the App
Service managed identity `Cognitive Services OpenAI User` on the OpenAI account.
That role covers inference and ARM account and deployment reads. See the [deployment settings](../infra/azure/README.md#azure-openai-embeddings), [EU Data Zone availability](https://learn.microsoft.com/en-us/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability#data-zone-standard) and [built-in role permissions](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/ai-machine-learning#cognitive-services-openai-user).

1. Apply the Knowledge migrations as the Entra SQL administrator before the updated
   API image goes live. For an existing environment, apply any pending migrations
   before merging to `master` because the API deployment runs on push.
2. Set the GitHub repository variable `DEPLOY_AZURE_OPENAI=true`. Keep
   `ENABLE_EMBEDDINGS=false` for the first run of the updated Azure infrastructure
   workflow. Confirm that the model and API are deployed and allow the managed
   identity's role assignment to propagate.
3. Set `ENABLE_EMBEDDINGS=true` and rerun the infrastructure workflow. It updates
   the App Service settings. Upload a small test document and verify that the job
   completes and writes vectors and token statistics. Existing current chunk sets
   can also be queued for embedding when processing starts.

Set `ENABLE_EMBEDDINGS=false` and rerun the infrastructure workflow to pause
processing. Keep `DEPLOY_AZURE_OPENAI=true` to continue managing the provisioned
account and deployment. The API identity also needs its existing application SQL
permissions for `knowledge`.

### Local development

Use an Azure Public Cloud OpenAI account with a `text-embedding-3-small` deployment
pinned to version `1` and `NoAutoUpgrade`. Set Endpoint and ResourceId for the same
account and set DeploymentName to the deployment alias. Grant your developer
identity `Cognitive Services OpenAI User` on that account.

Run `az login` locally. The singleton `DefaultAzureCredential` is shared with the
existing storage integration. It uses developer credentials locally and Managed
Identity in Azure. Set `AZURE_CLIENT_ID` when selecting a user-assigned identity.
Inference uses Azure.AI.OpenAI 2.1.0 / OpenAI 2.1.0 with Microsoft Entra authentication.
See [Azure embeddings and Entra prerequisites](https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/embeddings?view=foundry-classic).

Apply the Knowledge migrations through the existing release/migration process before
enabling processing.

```powershell
dotnet ef database update --project src/Modules/Knowledge/EnterpriseKnowledgeHub.Modules.Knowledge --startup-project src/Api/EnterpriseKnowledgeHub.Api --context KnowledgeDbContext
```

`20261118220346_AddDocumentEmbeddings` adds the embedding tables and snapshots
existing document titles into chunk sets. `20261124223511_AddDocumentEmbeddingUsage`
adds the token statistics table.

## Environment variables

Standard .NET configuration binds these environment variables to validated options.
Embeddings default to disabled, allowing existing environments to deploy the schema
before configuring Azure. Invalid model/dimension/input settings fail validation
even when disabled. Enabled processing additionally requires Endpoint, DeploymentName
and ResourceId. Bicep supplies these values for the hosted deployment. The following
example is for local configuration against the Bicep deployment. Restart API
instances after changing their environment.

```text
AI__Embeddings__Enabled=true
AI__Embeddings__Endpoint=https://YOUR-RESOURCE.openai.azure.com
AI__Embeddings__ResourceId=/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/YOUR-GROUP/providers/Microsoft.CognitiveServices/accounts/YOUR-RESOURCE
AI__Embeddings__DeploymentName=YOUR-EMBEDDING-DEPLOYMENT
AI__Embeddings__Model=text-embedding-3-small
AI__Embeddings__ModelVersion=1
AI__Embeddings__Dimensions=1536
AI__Embeddings__InputFormatVersion=title-section-text-v1
AI__Embeddings__BatchSize=32
AI__Embeddings__MaxInputTokens=8191
AI__Embeddings__MaxRequestTokens=16000
AI__Embeddings__RequestTimeoutSeconds=90
AI__Embeddings__RequestsPerMinute=20
AI__Embeddings__TokensPerMinute=20000

DocumentEmbeddingWorker__Enabled=true
DocumentEmbeddingWorker__PollSeconds=60
DocumentEmbeddingWorker__Concurrency=2
DocumentEmbeddingWorker__LeaseSeconds=120
DocumentEmbeddingWorker__RenewalSeconds=30
DocumentEmbeddingWorker__MaxAttempts=8
DocumentEmbeddingWorker__RetryBaseSeconds=10
DocumentEmbeddingWorker__RetryMaxSeconds=600
DocumentEmbeddingWorker__CompletedRetentionDays=30
DocumentEmbeddingWorker__MaintenanceBatchSize=100
```

These are non-secret examples. Keep the existing connection string/authentication
configuration. Use Managed Identity for hosted SQL access under existing conventions.
Set deployment rates below the capacity assigned to this application. Other
applications using the same Azure deployment are outside this rate limiter.
The deployment rate limits are shared across API instances through SQL. The previous
and current minute are counted together, conservatively protecting rolling-minute
boundaries at the cost of possible underutilization. Azure may still throttle due
to its own token estimates, request smoothing or other consumers. `Retry-After` and
`retry-after-ms` defer retries. SDK inference retries are disabled, leaving one
bounded worker retry policy. Per-input and aggregate token limits include context.

## Profiles, checkpoints and jobs

An immutable `EmbeddingProfiles` definition has a SHA-256 identity over provider,
model, actual deployed version, dimensions and input format version. Changing the
deployment alias alone does not change the embedding space. A material model,
version, dimension or input format change requires a new profile. Only the initial
model, input format and 1536-dimensional schema are supported by this implementation;
other dimensions require a schema migration and compatible application changes.
Historical profile definitions and vectors are retained.

`DocumentChunkingJob.Id` is the immutable ChunkSetId. Chunk publication and enqueueing
use the same KnowledgeDbContext transaction. Bounded discovery backfills existing
completed current sources and recovers missed notifications, including after a
disabled worker is re-enabled. One unique logical job owns an Organization,
ChunkSet and Profile combination. Newer chunk sets or a changed/deleted source make old work ineligible;
vectors can never be attached to a different chunk set. Old profile jobs are paused
when that profile is not active; selecting that profile again can resume them.

Each input is precisely:

```text
Document: <snapshotted title, if available>
Section: <heading path, if available>

<original persisted chunk content>
```

Absent labels are omitted, and the blank separator is emitted only when context
exists. Original chunk text and heading metadata remain separate and unchanged.
Current Markdown chunks already contain some context; the input builder deliberately
preserves it and counts the entire final input. No Organization IDs, job IDs or
other operational identifiers are included. SHA-256 hashes the exact UTF-8 input.
The configured model selects the tokenizer. `text-embedding-3-small` uses
`cl100k_base` to count the final input for batch sizing and deployment rate limits.
Oversized content fails with
`input_too_large_rechunk_with_smaller_limit`. Lower chunking limits and create a
new chunk set to retry.

Jobs fetch at most 32 missing chunks, split further at the aggregate token budget,
and keep each HTTP batch within one Organization. Provider response indexes map
vectors to inputs, regardless of response order. Count, index uniqueness/range,
1536 dimensions and finite values are checked. Each successful batch is committed
atomically. Saved vectors are the checkpoint. Completion walks bounded pages to
verify every expected chunk and input hash; stale hashes fail explicitly.

Claims use conditional SQL updates, including status/eligibility, an expiring lease
and a new ownership identifier. They work with READ_COMMITTED_SNAPSHOT without
READPAST assumptions. Each execution slot claims one job and has its own scoped
DbContext. Renewal uses another scope. Persistence, deferral and completion require
current ownership; loss of renewal cancels processing. No transaction spans an
Azure HTTP call. Before claiming its first job, the worker verifies that the
configured endpoint matches the account returned by ARM for the configured
resource ID. A successful match is cached for the lifetime of that app instance.
At the start of each processing pass, the worker also checks the deployment's
model, version, provisioning state and upgrade policy. Pause workers and retrieval before
repointing a deployment. See the [ARM account metadata reference](https://learn.microsoft.com/en-us/rest/api/aiservices/accountmanagement/accounts/get?view=rest-aiservices-accountmanagement-2024-10-01).

Runnable jobs and bounded discovery batches drain before idle polling. Transient
network/provider failures use capped exponential backoff with jitter. Permanent
processing failures become Failed and exhausted attempts become DeadLetter.
Shutdown leaves leases recoverable after expiry.

Successful jobs older than the retention period are deleted in bounded batches.
Failed, cancelled and active jobs remain available for investigation. Small
completion receipts survive cleanup so discovery and repeated enqueue requests
recognize previously verified results. Retrieval also uses these receipts to identify
searchable vectors. Chunk sets, vectors and profiles are retained.

### Deployment readiness failures

When readiness fails, the worker leaves jobs unclaimed and checks again on the
next poll. An endpoint mismatch, denied ARM access, missing resource, or
incompatible model version is logged as an error. Temporary problems such as
throttling, timeouts, and provisioning in progress are logged as warnings.
The log includes the deployment alias, error code, and any available HTTP status
and metadata needed to diagnose the failure.

To receive email notifications for errors that need operator action, send the
App Service console logs to Log Analytics and create a stateful Azure Monitor
log search alert with an email action group. Scope the alert to the API's App
Service and trigger when this query returns results. See the [App Service log collection guide](https://learn.microsoft.com/en-us/azure/app-service/tutorial-troubleshoot-monitor) and [Azure Monitor action groups](https://learn.microsoft.com/en-us/azure/azure-monitor/alerts/action-groups).

```kusto
AppServiceConsoleLogs
| where ResultDescription contains "Embedding deployment readiness blocked (operator action required)"
```

## Token statistics

`knowledge.DocumentEmbeddingUsage` stores one row per embedding batch response.
It records the Organization, document, embedding profile, UTC time and the batch's
`usage.prompt_tokens` count from Azure. A missing or invalid count is stored as
`NULL`. The application records its own request ID as the primary key and keeps
the Azure request ID when available. Replaying a write with the same request ID
counts once. Each new Azure call gets a new ID. Deployment throttling still uses
preflight token estimates. See [Azure embedding response](https://learn.microsoft.com/en-us/rest/api/microsoft-foundry/azureopenai/embeddings).

The usage write runs before vector validation and persistence. The worker logs
write failures and continues processing the batch. Calls without a readable
response and failed stats writes can leave gaps in the totals.

Usage rows survive completed job cleanup and deletion of a document or organization.
Each row keeps the organization and document IDs captured by the embedding job for
historical reporting. To purge older rows by age, set
`DocumentEmbeddingWorker__UsageRetentionDays` to the desired number of days.
Leaving it unset disables age-based deletion.

`KeepDocumentEmbeddingUsageAfterDeletion` removes the foreign key to documents
and preserves existing usage rows. A rollback to the previous schema can restore
the foreign key only while every usage row still has a matching document.

## Verification

```powershell
dotnet build EnterpriseKnowledgeHub.slnx
dotnet test EnterpriseKnowledgeHub.slnx

# An isolated, compatible SQL instance; tests create and delete uniquely named databases.
$env:EKH_TEST_SQLSERVER = '1'
$env:EKH_TEST_SQLSERVER_INSTANCE = '(localdb)\YOUR-SQL2025-INSTANCE'
dotnet test tests/Integration/EnterpriseKnowledgeHub.IntegrationTests --filter 'FullyQualifiedName~Embeddings'
```

Deterministic fake providers incur no Azure inference charges. SQLite tests use a
**test-only** binary vector converter for orchestration/transactions. They are not
proof of SQL vector compatibility or locking. SQL tests additionally verify native
vector round-trips, schema constraints, migrations, RCSI claims, concurrent enqueueing,
and shared deployment rates. Use a live Azure deployment to verify identity,
deployment metadata, network behavior and provider responses.
