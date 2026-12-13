targetScope = 'resourceGroup'

@description('deployAzureOpenAi and enableEmbeddings must both be true to configure chat.')
@allowed([true])
param embeddingsConfigured bool

@description('Chat requires a deployment alias different from the embedding deployment alias.')
@allowed([true])
param distinctDeploymentName bool

@description('Supply both the chat model and version to provision a deployment, or omit both to use an existing alias.')
@allowed([true])
param modelAndVersionPaired bool

output configurationValidated bool = embeddingsConfigured && distinctDeploymentName && modelAndVersionPaired
