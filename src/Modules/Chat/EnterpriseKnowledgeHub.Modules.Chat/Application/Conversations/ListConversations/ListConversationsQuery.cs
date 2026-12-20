using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed record ListConversationsQuery(ConversationCursor? Cursor) : IRequest<ListConversationsResult>;
