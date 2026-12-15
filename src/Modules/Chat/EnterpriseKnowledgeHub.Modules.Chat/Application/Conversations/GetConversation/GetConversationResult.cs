namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.GetConversation;

internal sealed record GetConversationResult(ConversationSummary Summary, IReadOnlyList<ConversationTurn> Turns);
