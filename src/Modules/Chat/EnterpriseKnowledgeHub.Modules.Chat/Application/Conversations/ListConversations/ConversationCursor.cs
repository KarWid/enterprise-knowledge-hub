namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed record ConversationCursor(DateTimeOffset UpdatedAt, Guid Id);
