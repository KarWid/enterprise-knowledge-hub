using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.CreateConversation;

internal sealed record CreateConversationCommand : IRequest<ConversationSummary>;
