using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed record ListConversationsQuery : IRequest<IReadOnlyList<ConversationSummary>>;
