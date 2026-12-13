targetScope = 'resourceGroup'

param appServicePlanName string
param apiAppName string
param location string
param appServicePlanSku string
param appLogLevel string
param containerRegistryName string
param sqlServerFullyQualifiedDomainName string
param sqlDatabaseName string
param staticWebAppHostname string
param blobStorageAccountUrl string
// Browser users authenticate through Microsoft Entra External ID. These
// values are independent of the workforce Entra tenant that owns Azure SQL.
param apiEntraTenantId string
param apiEntraAuthority string
param apiEntraClientId string
param acrPullRoleDefinitionId string
param enableStorageEventWebhook bool
param storageEventsTenantId string
param storageEventsAudience string
param storageEventsSenderApplicationId string
param storageAccountResourceId string
param enableEmbeddings bool
param embeddingSettings {
  endpoint: string
  resourceId: string
  deploymentName: string
  model: string
  modelVersion: string
  dimensions: int
  requestsPerMinute: int
  tokensPerMinute: int
  maxRequestTokens: int
}?
param chatDeploymentName string
param chatMaxOutputTokenCount int

resource containerRegistry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: containerRegistryName
}

resource appServicePlan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: appServicePlanName
  location: location
  kind: 'linux'
  sku: {
    name: appServicePlanSku
    tier: startsWith(appServicePlanSku, 'B') ? 'Basic' : startsWith(appServicePlanSku, 'S') ? 'Standard' : 'PremiumV3'
  }
  properties: {
    reserved: true
  }
}

resource apiApp 'Microsoft.Web/sites@2024-04-01' = {
  name: apiAppName
  location: location
  // The image itself is deliberately not declared here. The API deployment
  // workflow configures an immutable commit-SHA image after it builds it.
  kind: 'app,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    publicNetworkAccess: 'Enabled'
    siteConfig: {
      alwaysOn: true
      ftpsState: 'Disabled'
      healthCheckPath: '/health'
      minTlsVersion: '1.2'
      acrUseManagedIdentityCreds: true
    }
  }
}

resource apiAppSettings 'Microsoft.Web/sites/config@2024-04-01' = {
  parent: apiApp
  name: 'appsettings'
  properties: union({
    ASPNETCORE_ENVIRONMENT: 'Production'
    ASPNETCORE_URLS: 'http://+:8080'
    WEBSITES_PORT: '8080'
    // This overrides Logging:LogLevel:Default from appsettings.json. The
    // double-underscore notation maps to a hierarchical .NET configuration key.
    Logging__LogLevel__Default: appLogLevel
    // External ID uses a ciamlogin.com authority, not login.microsoftonline.com.
    AzureAd__Authority: apiEntraAuthority
    AzureAd__ClientId: apiEntraClientId
    // The SPA requests api://<client-id>/access_as_user, but this External ID
    // API issues access tokens whose aud claim is the raw API client ID.
    AzureAd__Audience: apiEntraClientId
    AzureAd__TenantId: apiEntraTenantId
    AzureAd__Scopes: 'access_as_user'
    // The browser application is the only production origin allowed by CORS.
    Cors__AllowedOrigins__0: 'https://${staticWebAppHostname}'
    // The API authenticates to Blob Storage through its system-assigned
    // identity, not a connection string or shared account key.
    BlobStorage__AccountUrl: blobStorageAccountUrl
    BlobStorage__ContainerName: 'documents'
    StorageEvents__Enabled: string(enableStorageEventWebhook)
    StorageEvents__TenantId: storageEventsTenantId
    StorageEvents__Audience: storageEventsAudience
    StorageEvents__SenderApplicationId: storageEventsSenderApplicationId
    StorageEvents__RequiredRole: 'AzureEventGridSecureWebhookSubscriber'
    StorageEvents__ExpectedSource: storageAccountResourceId
    DocumentUploadWorker__Enabled: 'true'
    AI__Embeddings__Enabled: string(enableEmbeddings)
    // In Azure, Active Directory Default resolves to this App Service's
    // system-assigned managed identity. No SQL password is configured.
    ConnectionStrings__EnterpriseKnowledgeHubDbConnectionString: 'Server=tcp:${sqlServerFullyQualifiedDomainName},1433;Initial Catalog=${sqlDatabaseName};Authentication=Active Directory Default;Encrypt=True;TrustServerCertificate=False;Connection Timeout=30;'
  }, embeddingSettings == null ? {} : {
    AI__Embeddings__Endpoint: embeddingSettings!.endpoint
    AI__Embeddings__ResourceId: embeddingSettings!.resourceId
    AI__Embeddings__DeploymentName: embeddingSettings!.deploymentName
    AI__Embeddings__Model: embeddingSettings!.model
    AI__Embeddings__ModelVersion: embeddingSettings!.modelVersion
    AI__Embeddings__Dimensions: string(embeddingSettings!.dimensions)
    AI__Embeddings__RequestsPerMinute: string(embeddingSettings!.requestsPerMinute)
    AI__Embeddings__TokensPerMinute: string(embeddingSettings!.tokensPerMinute)
    AI__Embeddings__MaxRequestTokens: string(embeddingSettings!.maxRequestTokens)
  }, empty(chatDeploymentName) ? {} : {
    AI__Chat__DeploymentName: chatDeploymentName
    AI__Chat__MaxOutputTokenCount: string(chatMaxOutputTokenCount)
  })
}

resource apiAcrPullRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: containerRegistry
  name: guid(containerRegistry.id, apiApp.id, acrPullRoleDefinitionId)
  properties: {
    principalId: apiApp.identity.principalId
    roleDefinitionId: acrPullRoleDefinitionId
    principalType: 'ServicePrincipal'
  }
}

output name string = apiApp.name
output defaultHostname string = apiApp.properties.defaultHostName
output managedIdentityPrincipalId string = apiApp.identity.principalId
