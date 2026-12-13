using EnterpriseKnowledgeHub.Contracts.Chat;
using EnterpriseKnowledgeHub.Modules.Chat.Application;

namespace EnterpriseKnowledgeHub.Api.Mappers;

internal static class ChatMapper
{
    internal static AskQuestionResponse MapToAskQuestionResponse(AskQuestionResult result) =>
        new(result.Answer, [.. result.Citations.Select(MapToChatCitationResponse)]);

    private static ChatCitationResponse MapToChatCitationResponse(ChatCitation citation) => new(
        citation.Id,
        citation.Passage.DocumentId,
        citation.Passage.DocumentTitle,
        citation.Passage.ChunkId,
        citation.Passage.SectionPath,
        citation.Passage.Text);
}
