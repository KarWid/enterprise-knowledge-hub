using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;

internal sealed class ListConversationsQueryHandler(
    ChatDbContext db, 
    IOrganizationAccessService organizationAccess)
    : IRequestHandler<ListConversationsQuery, ListConversationsResult>
{
    private const int PageSize = 20;

    public async ValueTask<ListConversationsResult> Handle(
        ListConversationsQuery request, 
        CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);

        var conversations = ConversationQueries
            .OwnedBy(db, membership)
            .AsNoTracking();

        if (request.Cursor is { } cursor)
        {
            conversations = conversations.Where(conversation =>
                conversation.UpdatedAt < cursor.UpdatedAt ||
                (conversation.UpdatedAt == cursor.UpdatedAt && conversation.Id.CompareTo(cursor.Id) > 0));
        }

        var page = await conversations
            .OrderByDescending(conversation => conversation.UpdatedAt)
            .ThenBy(conversation => conversation.Id)
            .Take(PageSize + 1)
            .Select(conversation => new ConversationSummary(
                conversation.Id,
                conversation.Title ?? ConversationSummary.DefaultTitle,
                conversation.CreatedAt,
                conversation.UpdatedAt))
            .ToListAsync(cancellationToken);

        if (page.Count <= PageSize)
        {
            return new ListConversationsResult(page, NextCursor: null);
        }

        page.RemoveAt(PageSize);
        
        var lastConversation = page[^1];
        var nextCursor = new ConversationCursor(lastConversation.UpdatedAt, lastConversation.Id);
        
        return new ListConversationsResult(page, nextCursor);
    }
}
