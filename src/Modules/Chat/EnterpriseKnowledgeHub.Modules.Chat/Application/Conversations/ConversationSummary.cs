namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations;

internal sealed record ConversationSummary(Guid Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    internal const string DefaultTitle = "New conversation";
}
