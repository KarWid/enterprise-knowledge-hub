using System.Text.Json;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations;

internal static class ConversationMapping
{
    internal static ChatCitation[] ReadCitations(ChatTurn turn) =>
        JsonSerializer.Deserialize<ChatCitation[]>(turn.CitationsJson, JsonSerializerOptions.Web)
        ?? throw new JsonException("Saved chat turn is missing citations.");

    internal static ConversationSummary Summarize(ChatConversation conversation) =>
        new(conversation.Id, conversation.Title ?? ConversationSummary.DefaultTitle, conversation.CreatedAt, conversation.UpdatedAt);

    internal static ConversationTurn MapTurn(ChatTurn turn, IReadOnlyList<ChatCitation> citations) =>
        new(turn.Id, turn.Question, turn.Answer, turn.HasSufficientContext, citations, turn.CreatedAt);
}
