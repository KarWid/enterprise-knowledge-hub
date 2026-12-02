targetScope = 'resourceGroup'

// Constrained parameters validate the combination before App Service receives
// settings that would prevent the API from starting or exceed its deployment quota.
@description('deployAzureOpenAi must be true when enableEmbeddings is true.')
@allowed([true])
param deploymentEnabled bool

@description('embeddingMaxRequestTokens must be less than or equal to embeddingTokensPerMinute.')
@allowed([true])
param requestTokenLimitWithinMinuteLimit bool

@description('embeddingTokensPerMinute must be less than or equal to openAiDeploymentCapacity multiplied by 1000.')
@allowed([true])
param tokenRateWithinDeploymentCapacity bool

output configurationValidated bool = deploymentEnabled && requestTokenLimitWithinMinuteLimit && tokenRateWithinDeploymentCapacity
