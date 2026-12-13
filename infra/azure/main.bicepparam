using './main.bicep'

// Copy this file per environment or supply these non-secret values on the command line.
param namePrefix = 'ekh'
param environment = 'dev'
param location = 'westeurope'
// External ID values used to validate browser access tokens in the API.
param apiEntraTenantId = '<external-id-tenant-id>'
param apiEntraAuthority = 'https://<external-id-subdomain>.ciamlogin.com/'
param apiEntraClientId = '<external-id-api-application-client-id>'

// This is the workforce Entra tenant associated with the Azure subscription.
// It owns the SQL administrator group and the App Service managed identity.
param sqlEntraTenantId = '<azure-workforce-tenant-id>'
param sqlEntraAdministratorName = '<entra-user-or-group-name>'
param sqlEntraAdministratorObjectId = '<entra-user-or-group-object-id>'
param appServicePlanSku = 'B1'
param staticWebAppSku = 'Free'

// Two-phase bootstrap; see docs/DocumentUploads.md. No Event Grid resources
// are created while deployStorageEventSubscription remains false.
param enableStorageEventWebhook = false
param storageEventsTenantId = ''
param storageEventsAudience = ''
param storageEventsSenderApplicationId = ''
param deployStorageEventSubscription = false

// Provision the account and access first, then enable document embedding generation.
param deployAzureOpenAi = false
param enableEmbeddings = false
param openAiLocation = 'westeurope'
// Use the model/version defaults in main.bicep and let Bicep derive the deployment alias.
param openAiDeploymentCapacity = 30
param embeddingRequestsPerMinute = 20
param embeddingTokensPerMinute = 20000
param embeddingMaxRequestTokens = 16000

// For a Terra trial, set deployAzureOpenAi and enableEmbeddings to true,
// then uncomment these parameters or set the corresponding GitHub variables.
// param openAiChatDeploymentName = 'knowledge-chat-terra-6-1'
// param openAiChatModel = 'gpt-6.1-terra'
// param openAiChatModelVersion = '2026-10-26'
// param openAiChatDeploymentCapacity = 10
// param chatMaxOutputTokenCount = 2048
