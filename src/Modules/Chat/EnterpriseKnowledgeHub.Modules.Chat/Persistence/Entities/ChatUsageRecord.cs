namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

public sealed class ChatUsageRecord
{
    public Guid Id { get; init; }
    public Guid OrganizationId { get; init; }
    public Guid UserId { get; init; }
    public Guid? ConversationId { get; init; }
    public long QueryEmbeddingTokens { get; init; }
    public long GenerationInputTokens { get; init; }
    public long GenerationOutputTokens { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
