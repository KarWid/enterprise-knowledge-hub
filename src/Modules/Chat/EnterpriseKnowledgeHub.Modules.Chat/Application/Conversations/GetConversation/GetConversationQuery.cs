using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.GetConversation;

internal sealed record GetConversationQuery(Guid ConversationId) : IRequest<GetConversationResult?>;
