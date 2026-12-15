using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;

internal sealed class ChatUsageRecorder(ChatDbContext db, TimeProvider clock)
{
    public async Task RecordAsync(
        IOrganizationMembership membership,
        Guid? conversationId,
        long queryEmbeddingTokens,
        long? generationInputTokens,
        long? generationOutputTokens)
    {
        if (queryEmbeddingTokens == 0 
            && generationInputTokens.GetValueOrDefault() == 0 
            && generationOutputTokens.GetValueOrDefault() == 0)
        {
            return;
        }

        db.UsageRecords.Add(new ChatUsageRecord
        {
            Id = Guid.NewGuid(),
            OrganizationId = membership.OrganizationId,
            UserId = membership.UserId,
            ConversationId = conversationId,
            QueryEmbeddingTokens = queryEmbeddingTokens,
            GenerationInputTokens = generationInputTokens.GetValueOrDefault(),
            GenerationOutputTokens = generationOutputTokens.GetValueOrDefault(),
            CreatedAt = clock.GetUtcNow()
        });

        // Inference can incur usage even when the caller disconnects or the turn later fails to save.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await db.SaveChangesAsync(deadline.Token);
    }
}
