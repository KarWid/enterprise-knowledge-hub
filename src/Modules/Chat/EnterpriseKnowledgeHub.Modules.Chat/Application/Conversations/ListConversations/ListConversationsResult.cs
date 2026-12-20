namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed record ListConversationsResult(
    IReadOnlyList<ConversationSummary> Conversations,
    ConversationCursor? NextCursor);
