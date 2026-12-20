using System.Globalization;
using EnterpriseKnowledgeHub.Contracts.Chat;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.GetConversation;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;

namespace EnterpriseKnowledgeHub.Api.Mappers;

internal static class ChatMapper
{
    internal static ConversationSummaryResponse MapConversationSummary(ConversationSummary summary) => new(
        summary.Id,
        summary.Title,
        summary.CreatedAt,
        summary.UpdatedAt);

    internal static ConversationPageResponse MapConversationPage(ListConversationsResult result) => new(
        result.Conversations.Select(MapConversationSummary).ToArray(),
        result.NextCursor is { } cursor ? FormattableString.Invariant($"{cursor.UpdatedAt.UtcTicks}.{cursor.Id:N}") : null);

    internal static bool TryParseConversationCursor(string? cursor, out ConversationCursor? parsedCursor)
    {
        parsedCursor = null;
        if (cursor is null)
        {
            return true;
        }

        var parts = cursor.Split('.');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
            ticks > DateTimeOffset.MaxValue.UtcTicks ||
            !Guid.TryParseExact(parts[1], "N", out var id))
        {
            return false;
        }

        parsedCursor = new ConversationCursor(new DateTimeOffset(ticks, TimeSpan.Zero), id);
        
        return true;
    }

    internal static ConversationDetailResponse MapConversation(GetConversationResult detail) => new(
        detail.Summary.Id,
        detail.Summary.Title,
        detail.Summary.CreatedAt,
        detail.Summary.UpdatedAt,
        detail.Turns.Select(MapTurn).ToArray());

    internal static ChatTurnResponse MapTurn(ConversationTurn turn) => new(
        turn.Id,
        turn.Question,
        turn.Answer,
        turn.HasSufficientContext,
        turn.Citations.Select(MapToChatCitationResponse).ToArray(),
        turn.CreatedAt);

    internal static ChatUsageResponse MapUsage(IReadOnlyList<ChatUserUsage> users) => new(
        users.Select(user => new ChatUserUsageResponse(
            user.UserId,
            user.QueryEmbeddingTokens,
            user.GenerationInputTokens,
            user.GenerationOutputTokens)).ToArray());

    private static ChatCitationResponse MapToChatCitationResponse(ChatCitation citation) => new(
        citation.Id,
        citation.Passage.DocumentId,
        citation.Passage.DocumentTitle,
        citation.Passage.ChunkId,
        citation.Passage.SectionPath,
        citation.Passage.Text);
}
