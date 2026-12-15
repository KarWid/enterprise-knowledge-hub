using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage;

internal static class ChatUsageReport
{
    internal static async Task<IReadOnlyList<ChatUserUsage>> SummarizeAsync(
        IQueryable<ChatUsageRecord> records, CancellationToken cancellationToken) =>
        await records.GroupBy(record => record.UserId)
            .OrderBy(group => group.Key)
            .Select(group => new ChatUserUsage(
                group.Key,
                group.Sum(record => record.QueryEmbeddingTokens),
                group.Sum(record => record.GenerationInputTokens),
                group.Sum(record => record.GenerationOutputTokens)))
            .ToListAsync(cancellationToken);
}
