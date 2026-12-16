# First Azure deployment

This infrastructure deliberately contains only the services used by the current application:

- Azure SQL Database with Microsoft Entra-only authentication
- Azure Blob Storage for original PDF and Markdown documents, with anonymous access and shared keys disabled
- A separate Standard GPv2 / Hot / LRS account for Event Grid dead letters, created when the webhook is enabled
- Blob service CORS limited to the deployed Static Web App origin (and Vite only in `dev`) for direct document uploads
- Azure Container Registry (ACR) for the API image
- Linux App Service for the API container
- Azure Static Web Apps for React
- Optional Azure OpenAI for document embeddings in the EU Data Zone

Key Vault is not deployed yet. The application no longer has a secret to store: App Service connects to SQL through its system-assigned managed identity. Add Key Vault only when the application has a real secret that cannot be eliminated.

## Folder layout

```text
infra/azure/
├── main.bicep                 # The composition root: deploy this file.
├── main.bicepparam            # Safe example values.
├── properties/
│   ├── resourceNames.bicep    # One deterministic name for every Azure resource.
│   └── roleDefinitions.bicep  # Azure built-in RBAC role IDs.
└── components/
    ├── containerRegistry.bicep
    ├── storage.bicep
    ├── storageAccess.bicep
    ├── eventGridDeadLetterStorage.bicep
    ├── documentUploadEvents.bicep
    ├── sqlDatabase.bicep
    ├── staticWebApp.bicep
    ├── azureOpenAi.bicep
    ├── openAiAccess.bicep
    └── appService.bicep
```

`main.bicep` is the only entry point. It calls each component and passes outputs forward. For example, SQL returns its server name and database name; App Service uses them to create the passwordless connection string.

The infrastructure deployment creates the App Service and its managed identity, but does not choose an API image. `deploy-api.yml` is the sole owner of the container image and deploys an immutable commit-SHA tag. This prevents a later infrastructure deployment from overwriting a working API image with a floating `latest` tag.

## Two Microsoft Entra directories

This deployment deliberately separates two identity responsibilities:

| Directory | Purpose | Bicep values |
| --- | --- | --- |
| Microsoft Entra External ID | The React SPA and API registrations; it issues customer access tokens. | `apiEntraTenantId`, `apiEntraAuthority`, `apiEntraClientId` |
| Workforce Microsoft Entra tenant associated with the Azure subscription | GitHub deployment identity, App Service managed identity, and Azure SQL administrator group. | `sqlEntraTenantId` |

Do not put the External ID tenant ID in `sqlEntraTenantId`. Azure SQL must use the workforce tenant that owns the Azure subscription.

## Is it safe to deploy twice?

Yes. Azure Resource Manager uses **Incremental** deployment by default:

- The first run creates resources.
- A later run finds resources with the same stable names and updates only configuration that changed.
- Role-assignment names are deterministic, so rerunning does not create duplicate `AcrPull` assignments.
- Removing a resource from Bicep does not delete it from Azure in Incremental mode. Delete resources deliberately after checking their data and dependencies.

Keep `namePrefix` and `environment` stable for an environment. Changing either changes generated names and creates a separate set of resources. Do not use Complete mode for this project because it can delete resources absent from the template.

## SQL authentication model

The logical SQL server is configured with a Microsoft Entra administrator and `azureADOnlyAuthentication: true`. SQL usernames and passwords cannot connect to it. The API connection string uses `Authentication=Active Directory Default`; in App Service this resolves to the app's system-assigned managed identity.

The SQL firewall still permits Azure-hosted services so App Service can reach the public SQL endpoint. Managed identity is authentication, not network access. Private networking can replace this later.

## First deployment

Before deployment, choose an Entra user or, preferably, an Entra security group that will administer the SQL server. You need its display name and object ID. The people who run migrations must be members of that group.

```powershell
az deployment group create `
  --resource-group <resource-group> `
  --template-file infra/azure/main.bicep `
  --parameters infra/azure/main.bicepparam `
  --parameters `
    apiEntraTenantId='<external-id-tenant-id>' `
    apiEntraAuthority='https://<external-id-subdomain>.ciamlogin.com/' `
    apiEntraClientId='<external-id-api-client-id>' `
    sqlEntraTenantId='<azure-workforce-tenant-id>' `
    sqlEntraAdministratorName='<entra-user-or-group-name>' `
    sqlEntraAdministratorObjectId='<entra-user-or-group-object-id>'
```

Record the deployment outputs: `apiUrl`, `staticWebAppUrl`, `apiAppName`, `apiManagedIdentityPrincipalId`, `sqlServerFullyQualifiedDomainName`, and `sqlDatabaseName`.

## Blob Storage

The deployment creates a private `documents` container. Anonymous blob access and shared-key authorization are disabled at the account level, and the container itself has no public access. The API's system-assigned managed identity receives `Storage Blob Data Contributor` on the storage account, which permits the upload, verification, cleanup, and user-delegation-SAS operations used by the Documents milestone without granting account-key access.

The Blob service CORS rule permits only `PUT` and `OPTIONS` from the deployed Static Web App origin (plus `http://localhost:5173` in `dev`) and only the headers required for a block-blob upload. CORS does not grant access: each direct upload requires the API to issue a short-lived, HTTPS-only, create-only user delegation SAS for one server-generated blob reference.

`BlobStorage__AccountUrl` is populated from the deployment automatically. For local development, set `BlobStorage__AccountUrl` to the development storage account's Blob endpoint and sign in with `az login`; the signed-in developer needs `Storage Blob Data Contributor` on that account. Do not use or commit a storage-account connection string.

## Document upload event deployment

For document upload events, follow the staged procedure in
[DocumentUploads.md](../../docs/DocumentUploads.md#remaining-azure-bootstrap-manual-do-not-run-as-part-of-local-tests).
Deploy with `ENABLE_STORAGE_EVENT_WEBHOOK=true` and
`DEPLOY_STORAGE_EVENT_SUBSCRIPTION=false` first: this prepares the system topic,
its managed identity, the dedicated dead-letter storage account and private
container, and Storage Blob Data Contributor on that account. After RBAC propagation and webhook readiness,
deploy again with both flags `true` to create the event subscription. No new
GitHub variable is needed. The original account remains the topic's source and
the API/browser document destination. Only the dedicated dead-letter account
receives the topic identity's blob-data role. It has no browser CORS rules and
disables anonymous access and shared keys. No Defender or automatic retention
deletion is enabled by these templates.

The existing `storageAccountName` output still identifies document storage.
New outputs `eventGridDeadLetterStorageAccountName` and
`eventGridDeadLetterStorageAccountId` identify the separate account (empty when
the event infrastructure is disabled). Its deterministic name uses `dl` instead
of the original account's `st` prefix, with the same environment suffix.

Incremental deployment does not remove older container- or account-scoped grants
on document storage, or move/delete old dead-letter blobs. Removing those old
topic grants after the destination switch is required to complete the isolation.
See the linked migration instructions for existing environments.
Similarly, setting the subscription flag back to false
does not delete or disable an already-created subscription.

## One-time database access setup

Bicep deploys Azure resources but does not execute T-SQL inside the database. After App Service exists, connect to the new database as the configured Entra SQL administrator using Azure Data Studio, SSMS, or the Azure portal Query Editor.

If you connect from your computer, first add your public IP under the SQL server's **Networking** page in the Azure portal. The `AllowAzureServices` rule does not include your laptop.

Run the following in the `EnterpriseKnowledgeHub` database. This creates the runtime database user without granting schema-change permissions.

First obtain the managed identity's **Application (client) ID**. The Bicep output named `apiManagedIdentityPrincipalId` is the identity's **Object (principal) ID**, which is useful as the lookup input but must not be used as the SQL user SID for an application identity.

```powershell
az ad sp show `
  --id <api-managed-identity-principal-id> `
  --query appId `
  --output tsv
```

Use the returned client ID in `@apiClientId` below. The SQL Entra administrator group continues to use its **Object ID**; this distinction is important because it is a group rather than an application identity.

```sql
USE [EnterpriseKnowledgeHub];
GO

-- Exact Azure App Service name.
DECLARE @apiUserName sysname = N'<api-app-name>';

-- App Service managed identity Application (client) ID. Do not use its Object ID.
DECLARE @apiClientId uniqueidentifier = '<api-managed-identity-client-id>';
DECLARE @apiSid nvarchar(max) =
    CONVERT(nvarchar(max), CONVERT(varbinary(16), @apiClientId), 1);

DECLARE @quotedApiUserName nvarchar(258) =
    N'[' + REPLACE(@apiUserName, N']', N']]') + N']';

-- Initial setup: create the contained Entra application user once.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @apiUserName)
BEGIN
    EXEC(
        N'CREATE USER ' + @quotedApiUserName +
        N' WITH SID = ' + @apiSid + N', TYPE = E;'
    );
END;

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members AS membership
    INNER JOIN sys.database_principals AS rolePrincipal
        ON rolePrincipal.principal_id = membership.role_principal_id
    INNER JOIN sys.database_principals AS memberPrincipal
        ON memberPrincipal.principal_id = membership.member_principal_id
    WHERE rolePrincipal.name = N'db_datareader'
        AND memberPrincipal.name = @apiUserName
)
BEGIN
    EXEC(N'ALTER ROLE db_datareader ADD MEMBER ' + @quotedApiUserName + N';');
END;

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_role_members AS membership
    INNER JOIN sys.database_principals AS rolePrincipal
        ON rolePrincipal.principal_id = membership.role_principal_id
    INNER JOIN sys.database_principals AS memberPrincipal
        ON memberPrincipal.principal_id = membership.member_principal_id
    WHERE rolePrincipal.name = N'db_datawriter'
        AND memberPrincipal.name = @apiUserName
)
BEGIN
    EXEC(N'ALTER ROLE db_datawriter ADD MEMBER ' + @quotedApiUserName + N';');
END;
```

The `SID`/`TYPE = E` form avoids requiring SQL Server to query Microsoft Graph when resolving the managed identity. The API can read and write data but cannot alter the database schema.

Do not drop and recreate this user during ordinary API deployments. A system-assigned managed identity changes only when the App Service resource is deleted and recreated. If that happens, or the API logs `Login failed for user '<token-identified principal>'`, confirm that the stored SID matches the current managed identity client ID. If it does not, run `DROP USER [<api-app-name>]` in `EnterpriseKnowledgeHub`, then rerun the script above with the new client ID.

## Run EF Core migrations manually

Run migrations as your Entra SQL administrator, not as the API managed identity. That keeps DDL permissions out of the running web application.

```powershell
az login

$env:ConnectionStrings__EnterpriseKnowledgeHubDbConnectionString = `
  'Server=tcp:<sql-server-fqdn>,1433;Initial Catalog=EnterpriseKnowledgeHub;Authentication=Active Directory Default;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'

Push-Location src
dotnet ef database update --project Modules/Organizations/EnterpriseKnowledgeHub.Modules.Organizations --startup-project Api/EnterpriseKnowledgeHub.Api --context OrganizationsDbContext
dotnet ef database update --project Modules/Identity/EnterpriseKnowledgeHub.Modules.Identity --startup-project Api/EnterpriseKnowledgeHub.Api --context IdentityDbContext
dotnet ef database update --project Modules/Knowledge/EnterpriseKnowledgeHub.Modules.Knowledge --startup-project Api/EnterpriseKnowledgeHub.Api --context KnowledgeDbContext
dotnet ef database update --project Modules/Chat/EnterpriseKnowledgeHub.Modules.Chat --startup-project Api/EnterpriseKnowledgeHub.Api --context ChatDbContext
Pop-Location

Remove-Item Env:ConnectionStrings__EnterpriseKnowledgeHubDbConnectionString
```

## GitHub Actions setup

[Deploy to Azure](../../.github/workflows/deploy.yml) runs after a deployment-related
push to `master`. It selects the stages affected by the push and runs
infrastructure first, followed by the API and web. The API stage checks `/health` before the
web stage can start. If a selected stage fails, later stages in that run stop.
Changes that Azure already applied stay in place.

To deploy manually, choose **Deploy to Azure** on `master` and select `all`,
`infrastructure`, `api`, or `web`. Apply any required [SQL migrations](#run-ef-core-migrations-manually)
as a SQL administrator before deploying the API version that needs them. For a
new environment, provision infrastructure first so you can set the app and
registry variables and the Static Web Apps token before publishing the applications.

### 1. Configure Azure login with OpenID Connect

Create a Microsoft Entra application/service principal for GitHub Actions and configure a federated credential for this repository's `master` branch. Store the following GitHub **repository variables**:

| Variable | Value |
| --- | --- |
| `AZURE_CLIENT_ID` | GitHub deployment application's client ID |
| `AZURE_TENANT_ID` | Microsoft Entra tenant ID |
| `AZURE_SUBSCRIPTION_ID` | Azure subscription ID |
| `AZURE_RESOURCE_GROUP` | Resource group containing these resources |
| `AZURE_NAME_PREFIX` | Same lowercase name prefix supplied to Bicep |
| `AZURE_ENVIRONMENT` | Same environment supplied to Bicep, for example `dev` |
| `AZURE_LOCATION` | Azure region, for example `westeurope` |
| `AZURE_APP_SERVICE_PLAN_SKU` | `B1`, `S1`, or `P0v3` |
| `AZURE_APP_LOG_LEVEL` | Optional minimum application log level: `Trace`, `Debug`, `Information`, `Warning`, `Error`, `Critical`, or `None`; defaults to `Information` |
| `AZURE_STATIC_WEB_APP_SKU` | `Free` or `Standard` |
| `AZURE_CONTAINER_REGISTRY_NAME` | Bicep `containerRegistryName` output |
| `AZURE_API_APP_NAME` | Bicep `apiAppName` output |
| `ENTRA_TENANT_ID` | Microsoft Entra External ID tenant ID used by the API |
| `ENTRA_AUTHORITY` | External ID authority, for example `https://<external-id-subdomain>.ciamlogin.com/` |
| `ENTRA_API_CLIENT_ID` | API app registration client ID from Microsoft Entra External ID |
| `ENABLE_STORAGE_EVENT_WEBHOOK` | `true` after the workforce-tenant webhook application and role assignments are ready; otherwise `false` |
| `DEPLOY_STORAGE_EVENT_SUBSCRIPTION` | Keep `false` until the authenticated webhook is deployed and healthy; set to `true` for phase two |
| `STORAGE_EVENTS_AUDIENCE` | Application (client) ID of the workforce-tenant webhook application, for example the `EKH Storage Events` app |
| `STORAGE_EVENTS_SENDER_APPLICATION_ID` | Verified application ID of the `Microsoft.EventGrid` enterprise application in the workforce tenant |
| `SQL_ENTRA_ADMINISTRATOR_NAME` | SQL Entra administrator group display name from the workforce tenant |
| `SQL_ENTRA_ADMINISTRATOR_OBJECT_ID` | SQL Entra administrator group object ID from the workforce tenant |

`AZURE_TENANT_ID` is the workforce tenant ID. The workflow also passes it to SQL as `sqlEntraTenantId`; there is no separate GitHub variable to maintain.

The same `AZURE_TENANT_ID` is passed as the Storage Event webhook tenant because
the webhook application and Event Grid service principal belong to the workforce
tenant. For phase two, set `DEPLOY_STORAGE_EVENT_SUBSCRIPTION` to `true` after
the webhook and its permissions are ready, then run **Deploy to Azure** with
target `infrastructure`. Changing a repository variable by itself does not trigger a workflow.

`ENTRA_API_CLIENT_ID` must be the API registration's raw client ID (a GUID), not
the full scope URI. This External ID API issues access tokens whose `aud` claim
is that raw client ID, so App Service uses the same value as `AzureAd__Audience`.
The browser still requests the API scope through `VITE_ENTRA_API_CLIENT_ID`, for
example `api://<api-client-id>/access_as_user`.

The deployment identity needs `Contributor` on the resource group and `User Access Administrator` because Bicep creates an RBAC assignment. It also needs `AcrPush` on ACR to build and push API images.

### Azure OpenAI embeddings

The infrastructure workflow reads these optional repository variables. Leave both
flags unset to deploy without OpenAI. Follow the [hosted rollout](../../docs/DocumentEmbeddings.md#hosted-rollout)
to provision the resource, migrate the database and enable processing.

| Variable | Default | Purpose |
| --- | --- | --- |
| `DEPLOY_AZURE_OPENAI` | `false` | Provision the OpenAI account and pinned embedding deployment |
| `ENABLE_EMBEDDINGS` | `false` | Enable API scheduling and worker processing after rollout |
| `AZURE_OPENAI_LOCATION` | `westeurope` | Azure OpenAI account region within the EU Data Zone |
| `AZURE_OPENAI_EMBEDDING_MODEL` | `text-embedding-3-small` | Model deployed in Azure and passed to the API |
| `AZURE_OPENAI_EMBEDDING_MODEL_VERSION` | `1` | Exact model version to deploy and pin |
| `AZURE_OPENAI_EMBEDDING_DEPLOYMENT_NAME` | Derived, e.g. `text-embedding-3-small-v1` | Optional override to reuse an existing deployment alias |
| `AZURE_OPENAI_DEPLOYMENT_CAPACITY` | `30` | Azure deployment capacity in units of 1,000 tokens per minute for this model |
| `EMBEDDING_REQUESTS_PER_MINUTE` | `20` | Application request rate across API instances |
| `EMBEDDING_TOKENS_PER_MINUTE` | `20000` | Application token rate across API instances |
| `EMBEDDING_MAX_REQUEST_TOKENS` | `16000` | Application token limit per request |

The deployment uses `DataZoneStandard` and `NoAutoUpgrade`. Bicep derives the alias
as `<model>-v<version>` unless you provide an override. The current API supports
`text-embedding-3-small` with 1,536 dimensions.

For an existing deployment named `embeddings-small-v1`, set
`AZURE_OPENAI_EMBEDDING_DEPLOYMENT_NAME=embeddings-small-v1` before rerunning
infrastructure if you want to keep using it. For a new model version, let Bicep
derive a fresh alias or supply a new versioned alias. Azure's incremental deployment
keeps the previous deployment, which continues to occupy its allocated quota.

Azure can process requests across the EU data zone. The
region setting applies only to the OpenAI account. The subscription needs
`Microsoft.CognitiveServices` registered and sufficient quota for the model and
SKU in the chosen region. If you change capacity, adjust the application rate
limits to stay within the deployed limits. See [regional availability](https://learn.microsoft.com/en-us/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability#data-zone-standard) and [Azure deployment quota](https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/quota).

Bicep disables key authentication and assigns `Cognitive Services OpenAI User`
on the account to the API's managed identity. App Service receives the embedding
settings from the same Bicep module that manages its other settings. Run
**Deploy to Azure** with target `infrastructure` on `master` after changing these variables.

### Azure OpenAI chat

Keep `DEPLOY_AZURE_OPENAI=true` and `ENABLE_EMBEDDINGS=true` for the chat
endpoint. Set the following GitHub repository variables and run
**Deploy to Azure** with target `infrastructure` on `master`.

| Variable | Default | Purpose |
| --- | --- | --- |
| `AZURE_OPENAI_CHAT_DEPLOYMENT_NAME` | Unset | Chat deployment alias. For the Terra trial, use `knowledge-chat-terra-6-1`. |
| `AZURE_OPENAI_CHAT_MODEL` | Unset | Use `gpt-6.1-terra` for the Terra trial. |
| `AZURE_OPENAI_CHAT_MODEL_VERSION` | Unset | Use `2026-10-26` for the Terra trial. |
| `AZURE_OPENAI_CHAT_DEPLOYMENT_CAPACITY` | `10` | Azure SKU capacity for a Bicep-managed chat deployment. |
| `CHAT_MAX_OUTPUT_TOKEN_COUNT` | `1024` | Use `2048` for the Terra trial. The limit covers reasoning tokens and the generated JSON. |

For an existing chat deployment in the same account, set its alias and leave the
model and version unset. Leaving all three unset keeps chat disabled. For a new
deployment, use a distinct alias and pick a model and version that support Azure
OpenAI v1 Chat Completions, structured outputs and `max_completion_tokens`.
Bicep provisions that deployment with
`DataZoneStandard` in the same Azure OpenAI account. Check availability and quota
for the account's region before running the workflow. [Regional availability](https://learn.microsoft.com/en-us/azure/foundry/foundry-models/concepts/models-sold-directly-by-azure-region-availability#data-zone-standard)

App Service receives `AI__Chat__DeploymentName` and
`AI__Chat__MaxOutputTokenCount` from Bicep. The API uses the existing managed
identity and account role assignment. Changing the alias or clearing the chat
variables changes App Service configuration. Incremental deployment retains
previous model deployments and their allocated quota.

### 2. Add the Static Web Apps token

Add one GitHub secret, `AZURE_STATIC_WEB_APPS_API_TOKEN`, after the infrastructure deployment creates the Static Web App. Retrieve it from the Azure portal. Never commit it.

### 3. Add frontend repository variables

These Vite values are embedded in the browser bundle and must not contain secrets.

| Variable | Value |
| --- | --- |
| `VITE_API_URL` | Bicep `apiUrl` output |
| `VITE_ENTRA_CLIENT_ID` | SPA app registration client ID |
| `VITE_ENTRA_AUTHORITY` | Entra / External ID authority URL |
| `VITE_ENTRA_ISSUER_HOST` | Issuer hostname used by MSAL |
| `VITE_ENTRA_REDIRECT_URI` | Bicep `staticWebAppUrl` output |
| `VITE_ENTRA_API_CLIENT_ID` | API scope, for example `api://<api-client-id>/access_as_user` |

Register `VITE_ENTRA_REDIRECT_URI` as a redirect URI in the SPA Microsoft Entra application before users sign in.
