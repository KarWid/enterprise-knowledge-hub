using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations;

internal static class ConversationQueries
{
    internal static IQueryable<ChatConversation> OwnedBy(ChatDbContext db, IOrganizationMembership membership) =>
        db.Conversations.Where(conversation =>
            conversation.OrganizationId == membership.OrganizationId 
            && conversation.UserId == membership.UserId);
}
