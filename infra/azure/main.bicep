targetScope = 'resourceGroup'

// main.bicep is the composition root for Azure. It contains no individual
// resource definitions: it chooses names, calls each component, and connects
// their outputs to the inputs of the next component.

@description('Lowercase alphanumeric prefix used in globally unique resource names.')
@minLength(3)
@maxLength(8)
param namePrefix string

@description('Environment name, for example dev, test, or prod.')
@minLength(2)
@maxLength(8)
param environment string

param location string = resourceGroup().location

@description('Microsoft Entra External ID tenant ID that issues browser access tokens for the API.')
param apiEntraTenantId string

@description('External ID authority URL, for example https://contoso.ciamlogin.com/.')
param apiEntraAuthority string

@description('Application (client) ID of the API registration in Microsoft Entra External ID.')
param apiEntraClientId string

@description('Enable the configured workforce Entra webhook and prepare its Event Grid topic, identity and dead-letter RBAC. Missing settings fail startup.')
param enableStorageEventWebhook bool = false

@description('Workforce Microsoft Entra tenant that issues Event Grid webhook tokens.')
param storageEventsTenantId string = ''

@description('Application (client) ID of the webhook application registered in the workforce tenant.')
param storageEventsAudience string = ''

@description('Application ID of the Microsoft.EventGrid service principal authorized to call the webhook.')
param storageEventsSenderApplicationId string = ''

@description('Enable only in a later deployment, after the webhook is live and the prepared topic identity RBAC has propagated.')
param deployStorageEventSubscription bool = false

@description('Provision an Azure OpenAI account, an EU Data Zone Standard embedding deployment, and App Service access.')
param deployAzureOpenAi bool = false

@description('Enable embedding generation on the App Service after the Azure OpenAI deployment and its role assignment are ready.')
param enableEmbeddings bool = false

@description('EU Azure region supporting text-embedding-3-small version 1 in Data Zone Standard.')
@allowed([
  'francecentral'
  'germanywestcentral'
  'italynorth'
  'polandcentral'
  'spaincentral'
  'swedencentral'
  'westeurope'
])
param openAiLocation string = 'westeurope'

@description('Embedding model supported by the application tokenizer and vector schema.')
@allowed(['text-embedding-3-small'])
param openAiEmbeddingModel string = 'text-embedding-3-small'

@description('Exact Azure OpenAI model version to deploy and pin.')
@minLength(1)
// Leave space for the model name and "-v" in the 64-character deployment alias.
@maxLength(40)
param openAiEmbeddingModelVersion string = '1'

@description('Deployment alias. Defaults to the model and version. Supply an explicit alias to reuse an existing deployment.')
@minLength(1)
@maxLength(64)
param openAiEmbeddingDeploymentName string = '${openAiEmbeddingModel}-v${openAiEmbeddingModelVersion}'

@description('Azure OpenAI deployment capacity in thousands of tokens per minute.')
@minValue(1)
param openAiDeploymentCapacity int = 30

@description('Maximum embedding requests scheduled by the application per minute.')
@minValue(1)
@maxValue(100000)
param embeddingRequestsPerMinute int = 20

@description('Maximum estimated embedding input tokens scheduled by the application per minute.')
@minValue(8191)
param embeddingTokensPerMinute int = 20000

@description('Maximum estimated embedding input tokens in a single request.')
@minValue(8191)
@maxValue(300000)
param embeddingMaxRequestTokens int = 16000

@description('Chat deployment alias. Leave empty to disable chat. Use an existing alias or supply a model and version to deploy it.')
@maxLength(64)
param openAiChatDeploymentName string = ''

@description('Azure OpenAI chat model that supports structured outputs with the API client.')
param openAiChatModel string = ''

@description('Exact chat model version for the EU Data Zone Standard deployment.')
param openAiChatModelVersion string = ''

@description('Chat model deployment capacity in Azure SKU capacity units.')
@minValue(1)
param openAiChatDeploymentCapacity int = 10

@description('Maximum number of output tokens per chat completion.')
@minValue(1)
param chatMaxOutputTokenCount int = 1024

var chatDeploymentName = trim(openAiChatDeploymentName)
var chatModel = trim(openAiChatModel)
var chatModelVersion = trim(openAiChatModelVersion)
var configureChat = !empty(chatDeploymentName) || !empty(chatModel) || !empty(chatModelVersion)

@description('Workforce Microsoft Entra tenant ID associated with the Azure subscription and Azure SQL server.')
param sqlEntraTenantId string

@description('Display name or user principal name of the Microsoft Entra user or group that administers Azure SQL.')
param sqlEntraAdministratorName string

@description('Object ID of the Microsoft Entra user or group that administers Azure SQL.')
param sqlEntraAdministratorObjectId string

@allowed([
  'B1'
  'S1'
  'P0v3'
])
param appServicePlanSku string = 'B1'

@description('Minimum severity written by application loggers.')
@allowed([
  'Trace'
  'Debug'
  'Information'
  'Warning'
  'Error'
  'Critical'
  'None'
])
param appLogLevel string = 'Information'

@allowed([
  'Free'
  'Standard'
])
param staticWebAppSku string = 'Free'

module names 'properties/resourceNames.bicep' = {
  name: 'resource-names'
  params: {
    namePrefix: namePrefix
    environment: environment
  }
}

module roles 'properties/roleDefinitions.bicep' = {
  name: 'role-definitions'
}

// Bicep assertions are still experimental. This conditional, resource-free
// module provides stable parameter validation whenever webhook infrastructure
// is requested. It also rejects a subscription whose webhook is disabled.
module storageEventConfigurationValidation 'properties/storageEventConfigurationValidation.bicep' = if (enableStorageEventWebhook || deployStorageEventSubscription) {
  name: 'storage-event-configuration-validation'
  params: {
    webhookEnabled: enableStorageEventWebhook
    tenantId: storageEventsTenantId
    audience: storageEventsAudience
    senderApplicationId: storageEventsSenderApplicationId
  }
}

module embeddingConfigurationValidation 'properties/embeddingConfigurationValidation.bicep' = if (enableEmbeddings) {
  name: 'embedding-configuration-validation'
  params: {
    deploymentEnabled: deployAzureOpenAi
    // The expressions are evaluated by ARM against the validation module's allowed values.
    requestTokenLimitWithinMinuteLimit: any(embeddingMaxRequestTokens <= embeddingTokensPerMinute)
    tokenRateWithinDeploymentCapacity: any(embeddingTokensPerMinute <= openAiDeploymentCapacity * 1000)
  }
}

module chatConfigurationValidation 'properties/chatConfigurationValidation.bicep' = if (configureChat) {
  name: 'chat-configuration-validation'
  params: {
    embeddingsConfigured: any(deployAzureOpenAi && enableEmbeddings)
    distinctDeploymentName: any(!empty(chatDeploymentName) && toLower(chatDeploymentName) != toLower(openAiEmbeddingDeploymentName))
    modelAndVersionPaired: any(empty(chatModel) == empty(chatModelVersion))
  }
}

module containerRegistry 'components/containerRegistry.bicep' = {
  name: 'container-registry'
  params: {
    name: names.outputs.containerRegistryName
    location: location
  }
}

module staticWebApp 'components/staticWebApp.bicep' = {
  name: 'static-web-app'
  params: {
    name: names.outputs.staticWebAppName
    location: location
    skuName: staticWebAppSku
  }
}

module sqlDatabase 'components/sqlDatabase.bicep' = {
  name: 'sql-database'
  params: {
    serverName: names.outputs.sqlServerName
    databaseName: 'EnterpriseKnowledgeHub'
    location: location
    sqlEntraTenantId: sqlEntraTenantId
    entraAdministratorName: sqlEntraAdministratorName
    entraAdministratorObjectId: sqlEntraAdministratorObjectId
  }
}

module storage 'components/storage.bicep' = {
  name: 'storage'
  params: {
    name: names.outputs.storageAccountName
    location: location
    // Direct browser uploads require Blob service CORS. Keep the rule limited
    // to this Static Web App, with the Vite origin available only in dev.
    allowedOrigins: environment == 'dev'
      ? [
          'https://${staticWebApp.outputs.defaultHostname}'
          'http://localhost:5173'
        ]
      : [
          'https://${staticWebApp.outputs.defaultHostname}'
        ]
  }
}

module azureOpenAi 'components/azureOpenAi.bicep' = if (deployAzureOpenAi) {
  name: 'azure-openai'
  params: {
    name: names.outputs.openAiAccountName
    location: openAiLocation
    deploymentName: openAiEmbeddingDeploymentName
    deploymentCapacity: openAiDeploymentCapacity
    embeddingModelName: openAiEmbeddingModel
    embeddingModelVersion: openAiEmbeddingModelVersion
    chatDeployment: (configureChat && !empty(chatModel))
      ? {
          name: chatDeploymentName
          model: chatModel
          version: chatModelVersion
          capacity: openAiChatDeploymentCapacity
        }
      : null
  }
  dependsOn: [embeddingConfigurationValidation, chatConfigurationValidation]
}

module appService 'components/appService.bicep' = {
  name: 'app-service'
  params: {
    appServicePlanName: names.outputs.appServicePlanName
    apiAppName: names.outputs.apiAppName
    location: location
    appServicePlanSku: appServicePlanSku
    appLogLevel: appLogLevel
    containerRegistryName: containerRegistry.outputs.name
    sqlServerFullyQualifiedDomainName: sqlDatabase.outputs.fullyQualifiedDomainName
    sqlDatabaseName: sqlDatabase.outputs.databaseName
    staticWebAppHostname: staticWebApp.outputs.defaultHostname
    blobStorageAccountUrl: storage.outputs.blobServiceUrl
    apiEntraTenantId: apiEntraTenantId
    apiEntraAuthority: apiEntraAuthority
    apiEntraClientId: apiEntraClientId
    acrPullRoleDefinitionId: roles.outputs.acrPullRoleDefinitionId
    enableStorageEventWebhook: enableStorageEventWebhook
    storageEventsTenantId: storageEventsTenantId
    storageEventsAudience: storageEventsAudience
    storageEventsSenderApplicationId: storageEventsSenderApplicationId
    storageAccountResourceId: storage.outputs.id
    enableEmbeddings: enableEmbeddings
    embeddingSettings: (enableEmbeddings && deployAzureOpenAi)
      ? {
          endpoint: azureOpenAi!.outputs.endpoint
          resourceId: azureOpenAi!.outputs.accountResourceId
          deploymentName: azureOpenAi!.outputs.embeddingDeploymentName
          model: azureOpenAi!.outputs.modelName
          modelVersion: azureOpenAi!.outputs.modelVersion
          dimensions: azureOpenAi!.outputs.dimensions
          requestsPerMinute: embeddingRequestsPerMinute
          tokensPerMinute: embeddingTokensPerMinute
          maxRequestTokens: embeddingMaxRequestTokens
        }
      : null
    chatDeploymentName: deployAzureOpenAi && !empty(chatModel) ? azureOpenAi!.outputs.chatDeploymentName : chatDeploymentName
    chatMaxOutputTokenCount: chatMaxOutputTokenCount
  }
  dependsOn: [storageEventConfigurationValidation, embeddingConfigurationValidation, chatConfigurationValidation]
}

module openAiAccess 'components/openAiAccess.bicep' = if (deployAzureOpenAi) {
  name: 'openai-access'
  params: {
    accountName: azureOpenAi!.outputs.accountName
    principalId: appService.outputs.managedIdentityPrincipalId
    openAiUserRoleDefinitionId: roles.outputs.openAiUserRoleDefinitionId
  }
}

module storageAccess 'components/storageAccess.bicep' = {
  name: 'storage-access'
  params: {
    storageAccountName: storage.outputs.name
    principalId: appService.outputs.managedIdentityPrincipalId
    storageBlobDataContributorRoleDefinitionId: roles.outputs.storageBlobDataContributorRoleDefinitionId
  }
}

module eventGridDeadLetterStorage 'components/eventGridDeadLetterStorage.bicep' = if (enableStorageEventWebhook || deployStorageEventSubscription) {
  name: 'event-grid-dead-letter-storage'
  params: {
    name: names.outputs.eventGridDeadLetterStorageAccountName
    location: location
  }
  dependsOn: [storageEventConfigurationValidation]
}

module documentUploadEvents 'components/documentUploadEvents.bicep' = if (enableStorageEventWebhook || deployStorageEventSubscription) {
  name: 'document-upload-events'
  params: {
    storageAccountName: storage.outputs.name
    documentsContainerName: storage.outputs.documentsContainerName
    deadLetterStorageAccountName: eventGridDeadLetterStorage!.outputs.name
    deadLetterContainerName: eventGridDeadLetterStorage!.outputs.containerName
    location: location
    deploySubscription: deployStorageEventSubscription
    storageBlobDataContributorRoleDefinitionId: roles.outputs.storageBlobDataContributorRoleDefinitionId
    webhookUrl: 'https://${appService.outputs.defaultHostname}/webhooks/storage-events'
    webhookTenantId: storageEventsTenantId
    webhookAudience: storageEventsAudience
  }
}

output apiAppName string = appService.outputs.name
output apiUrl string = 'https://${appService.outputs.defaultHostname}'
output staticWebAppName string = staticWebApp.outputs.name
output staticWebAppUrl string = 'https://${staticWebApp.outputs.defaultHostname}'
output containerRegistryName string = containerRegistry.outputs.name
output containerRegistryLoginServer string = containerRegistry.outputs.loginServer
output sqlServerFullyQualifiedDomainName string = sqlDatabase.outputs.fullyQualifiedDomainName
output sqlDatabaseName string = sqlDatabase.outputs.databaseName
output storageAccountName string = storage.outputs.name
output blobStorageAccountUrl string = storage.outputs.blobServiceUrl
output apiManagedIdentityPrincipalId string = appService.outputs.managedIdentityPrincipalId
output openAiAccountName string = deployAzureOpenAi ? azureOpenAi!.outputs.accountName : ''
output openAiAccountResourceId string = deployAzureOpenAi ? azureOpenAi!.outputs.accountResourceId : ''
output openAiEndpoint string = deployAzureOpenAi ? azureOpenAi!.outputs.endpoint : ''
output openAiEmbeddingDeploymentName string = deployAzureOpenAi ? azureOpenAi!.outputs.embeddingDeploymentName : ''
output eventGridDeadLetterStorageAccountName string = (enableStorageEventWebhook || deployStorageEventSubscription)
  ? eventGridDeadLetterStorage!.outputs.name
  : ''
output eventGridDeadLetterStorageAccountId string = (enableStorageEventWebhook || deployStorageEventSubscription)
  ? eventGridDeadLetterStorage!.outputs.id
  : ''
