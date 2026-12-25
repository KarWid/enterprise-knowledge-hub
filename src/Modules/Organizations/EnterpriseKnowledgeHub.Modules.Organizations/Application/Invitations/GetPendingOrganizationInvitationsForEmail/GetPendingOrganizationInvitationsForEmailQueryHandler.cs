using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.GetPendingOrganizationInvitationsForEmail;

internal sealed class GetPendingOrganizationInvitationsForEmailQueryHandler(OrganizationsDbContext _db)
    : IRequestHandler<GetPendingOrganizationInvitationsForEmailQuery, GetPendingOrganizationInvitationsForEmailResult>
{
    public async ValueTask<GetPendingOrganizationInvitationsForEmailResult> Handle(
        GetPendingOrganizationInvitationsForEmailQuery request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var now = DateTime.UtcNow;

        var invitations = await _db.OrganizationInvitations
            .Where(i => i.Email == email && i.Status == InvitationStatus.Pending && i.ExpiresAt > now)
            .Join(
                _db.Organizations, 
                invitation => invitation.OrganizationId, 
                organization => organization.Id,
                (invitation, organization) => new PendingOrganizationInvitationItem(
                    invitation.Id, invitation.OrganizationId, organization.Name, invitation.ExpiresAt))
            .ToListAsync(cancellationToken);

        return new GetPendingOrganizationInvitationsForEmailResult(invitations);
    }
}
