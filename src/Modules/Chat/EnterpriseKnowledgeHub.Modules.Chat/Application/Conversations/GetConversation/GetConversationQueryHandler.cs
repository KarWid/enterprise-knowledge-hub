using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.GetConversation;

internal sealed class GetConversationQueryHandler(ChatDbContext db, IOrganizationAccessService organizationAccess)
    : IRequestHandler<GetConversationQuery, GetConversationResult?>
{
    public async ValueTask<GetConversationResult?> Handle(GetConversationQuery request, CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);
        
        var conversation = await ConversationQueries
            .OwnedBy(db, membership)
            .AsNoTracking()
            .SingleOrDefaultAsync(conversation => conversation.Id == request.ConversationId, cancellationToken);
        
        if (conversation is null)
        {
            return null;
        }

        var turns = await db.Turns
            .AsNoTracking()
            .Where(turn => turn.ConversationId == conversation.Id && turn.CreatedAt <= conversation.UpdatedAt)
            .OrderBy(turn => turn.CreatedAt)
            .ThenBy(turn => turn.Id)
            .ToListAsync(cancellationToken);

        return new GetConversationResult(
            ConversationMapping.Summarize(conversation),
            turns.Select(turn => ConversationMapping.MapTurn(turn, ConversationMapping.ReadCitations(turn))).ToArray());
    }
}
