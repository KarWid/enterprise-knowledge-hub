targetScope = 'resourceGroup'

param name string
param location string
param deploymentName string
param deploymentCapacity int
param embeddingModelName string
param embeddingModelVersion string
param chatDeployment {
  name: string
  model: string
  version: string
  capacity: int
}?

resource account 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: name
  location: location
  kind: 'OpenAI'
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: name
    disableLocalAuth: true
    // App Service reaches this endpoint through its public outbound network.
    publicNetworkAccess: 'Enabled'
  }
}

resource deployment 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: account
  name: deploymentName
  sku: {
    name: 'DataZoneStandard'
    capacity: deploymentCapacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: embeddingModelName
      version: embeddingModelVersion
    }
    versionUpgradeOption: 'NoAutoUpgrade'
  }
}

resource chatModelDeployment 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = if (chatDeployment != null) {
  parent: account
  name: chatDeployment!.name
  sku: {
    name: 'DataZoneStandard'
    capacity: chatDeployment!.capacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: chatDeployment!.model
      version: chatDeployment!.version
    }
    versionUpgradeOption: 'NoAutoUpgrade'
  }
  dependsOn: [deployment]
}

output accountName string = account.name
output accountResourceId string = account.id
output endpoint string = account.properties.endpoint!
output embeddingDeploymentName string = deployment.name
output modelName string = embeddingModelName
output modelVersion string = embeddingModelVersion
output dimensions int = 1536
output chatDeploymentName string = chatDeployment != null ? chatModelDeployment!.name : ''
