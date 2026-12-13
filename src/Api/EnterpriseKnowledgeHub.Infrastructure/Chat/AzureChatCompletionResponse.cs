namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed record AzureChatCompletionResponse(AzureChatCompletionChoice?[]? Choices);
