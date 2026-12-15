using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.AskConversationQuestion;

internal sealed record AskConversationQuestionCommand(
    Guid ConversationId, 
    string Question) : IRequest<ConversationTurn?>;
