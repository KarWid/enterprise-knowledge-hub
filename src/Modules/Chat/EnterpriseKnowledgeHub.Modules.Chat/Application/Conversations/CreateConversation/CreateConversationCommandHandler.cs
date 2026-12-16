using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.CreateConversation;

internal sealed class CreateConversationCommandHandler(
    ChatDbContext db, 
    IOrganizationAccessService organizationAccess, 
    TimeProvider clock)
    : IRequestHandler<CreateConversationCommand, ConversationSummary>
{
    public async ValueTask<ConversationSummary> Handle(CreateConversationCommand request, CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);
        
        var conversation = new ChatConversation(membership.OrganizationId, membership.UserId, clock.GetUtcNow());

        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        
        return ConversationMapping.Summarize(conversation);
    }
}
