using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence;
using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetOrganizationChatUsage;

internal sealed class GetOrganizationChatUsageQueryHandler(
    ChatDbContext db, 
    IOrganizationAccessService organizationAccess)
    : IRequestHandler<GetOrganizationChatUsageQuery, IReadOnlyList<ChatUserUsage>>
{
    public async ValueTask<IReadOnlyList<ChatUserUsage>> Handle(GetOrganizationChatUsageQuery request, CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);
        
        var records = db.UsageRecords
            .Where(record => record.OrganizationId == membership.OrganizationId);
        
        return await ChatUsageReport.SummarizeAsync(records, cancellationToken);
    }
}
