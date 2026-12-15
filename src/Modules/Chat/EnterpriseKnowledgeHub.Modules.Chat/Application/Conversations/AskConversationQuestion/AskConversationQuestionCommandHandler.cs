using System.Text.Json;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.BuildingBlocks.Text;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.AskConversationQuestion;

internal sealed class AskConversationQuestionCommandHandler(
    ChatDbContext db,
    IOrganizationAccessService organizationAccess,
    IKnowledgeRetriever knowledgeRetriever,
    GroundedAnswerGenerator groundedAnswerGenerator,
    ChatUsageRecorder chatUsageRecorder,
    TimeProvider clock)
    : IRequestHandler<AskConversationQuestionCommand, ConversationTurn?>
{
    private const int HistoryLimit = 4;
    private const int HistoryQuestionLimit = 800;
    private const int HistoryAnswerLimit = 1600;

    public async ValueTask<ConversationTurn?> Handle(AskConversationQuestionCommand request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Question);
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);

        var conversation = await ConversationQueries
            .OwnedBy(db, membership)
            .SingleOrDefaultAsync(conversation => conversation.Id == request.ConversationId, cancellationToken);

        if (conversation is null)
        {
            return null;
        }

        var history = await db.Turns
            .AsNoTracking()
            .Where(turn => turn.ConversationId == conversation.Id && turn.CreatedAt <= conversation.UpdatedAt)
            .OrderByDescending(turn => turn.CreatedAt)
            .Take(HistoryLimit)
            .ToListAsync(cancellationToken);

        history.Reverse();

        var question = request.Question.Trim();
        var historyForModel = await PrepareHistoryAsync(history, cancellationToken);
        
        var answer = await groundedAnswerGenerator.GenerateAsync(
            question,
            historyForModel,
            tokens => chatUsageRecorder.RecordAsync(membership, conversation.Id, tokens, 0, 0),
            tokens => chatUsageRecorder.RecordAsync(membership, conversation.Id, 0, tokens.InputTokens, tokens.OutputTokens),
            cancellationToken);

        var now = clock.GetUtcNow();
        var citationsJson = JsonSerializer.Serialize(answer.Citations, JsonSerializerOptions.Web);
        var turn = conversation.AddTurn(
            question,
            answer.Answer,
            answer.Citations.Count > 0,
            citationsJson,
            now);

        db.Turns.Add(turn);
        await db.SaveChangesAsync(cancellationToken);

        return ConversationMapping.MapTurn(turn, answer.Citations);
    }

    private async Task<IReadOnlyList<ChatHistoryTurn>> PrepareHistoryAsync(
        IReadOnlyList<ChatTurn> turns, CancellationToken cancellationToken)
    {
        var turnsWithCitations = new List<(ChatTurn Turn, Guid[] CitedChunkIds)>(turns.Count);
        var allCitedChunkIds = new HashSet<Guid>();

        foreach (var turn in turns)
        {
            var citations = ConversationMapping.ReadCitations(turn);
            var citedChunkIds = citations.Select(citation => citation.Passage.ChunkId).ToArray();

            turnsWithCitations.Add((turn, citedChunkIds));
            allCitedChunkIds.UnionWith(citedChunkIds);
        }

        var searchableChunkIds = new HashSet<Guid>();
        if (allCitedChunkIds.Count > 0)
        {
            var eligibleChunkIds = await knowledgeRetriever.GetSearchableChunkIdsAsync(
                allCitedChunkIds.ToArray(), cancellationToken);
            searchableChunkIds.UnionWith(eligibleChunkIds);
        }

        var history = new List<ChatHistoryTurn>(turns.Count);
        foreach (var (turn, citedChunkIds) in turnsWithCitations)
        {
            var question = TextTruncation.Truncate(turn.Question, HistoryQuestionLimit);
            string? answer = null;
            if (citedChunkIds.Length > 0 && citedChunkIds.All(searchableChunkIds.Contains))
            {
                answer = TextTruncation.Truncate(turn.Answer, HistoryAnswerLimit);
            }

            history.Add(new ChatHistoryTurn(question, answer));
        }

        return history;
    }
}
