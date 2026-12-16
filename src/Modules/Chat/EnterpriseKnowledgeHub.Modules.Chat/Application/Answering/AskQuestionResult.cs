namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;

internal sealed record AskQuestionResult(string Answer, IReadOnlyList<ChatCitation> Citations);
