using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed class ListConversationsQueryHandler(
    ChatDbContext db, 
    IOrganizationAccessService organizationAccess)
    : IRequestHandler<ListConversationsQuery, IReadOnlyList<ConversationSummary>>
{
    public async ValueTask<IReadOnlyList<ConversationSummary>> Handle(
        ListConversationsQuery request, 
        CancellationToken cancellationToken)
    {
        // TODO @KWidla: 
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);

        return await ConversationQueries
            .OwnedBy(db, membership)
            .AsNoTracking()
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ThenBy(conversation => conversation.Id)
            .Select(conversation => new ConversationSummary(
                conversation.Id,
                conversation.Title ?? ConversationSummary.DefaultTitle,
                conversation.CreatedAt,
                conversation.UpdatedAt))
            .ToListAsync(cancellationToken);
    }
}
