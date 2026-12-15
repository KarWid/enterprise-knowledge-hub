using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetChatUsage;

internal sealed class GetChatUsageQueryHandler(ChatDbContext db, IOrganizationAccessService organizationAccess)
    : IRequestHandler<GetChatUsageQuery, IReadOnlyList<ChatUserUsage>>
{
    public async ValueTask<IReadOnlyList<ChatUserUsage>> Handle(GetChatUsageQuery request, CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);
        
        var records = db.UsageRecords
            .Where(record => 
                record.OrganizationId == membership.OrganizationId 
                && record.UserId == membership.UserId);

        return await ChatUsageReport.SummarizeAsync(records, cancellationToken);
    }
}
