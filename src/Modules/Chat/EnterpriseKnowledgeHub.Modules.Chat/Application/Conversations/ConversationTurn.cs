using EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations;

internal sealed record ConversationTurn(
    Guid Id,
    string Question,
    string Answer,
    bool HasSufficientContext,
    IReadOnlyList<ChatCitation> Citations,
    DateTimeOffset CreatedAt);
