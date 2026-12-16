namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;

internal sealed record ChatUserUsage(
    Guid UserId, 
    long QueryEmbeddingTokens, 
    long GenerationInputTokens, 
    long GenerationOutputTokens);
