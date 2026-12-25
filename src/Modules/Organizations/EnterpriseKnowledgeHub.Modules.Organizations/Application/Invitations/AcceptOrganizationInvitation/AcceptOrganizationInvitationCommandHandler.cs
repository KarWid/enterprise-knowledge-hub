using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.AcceptOrganizationInvitation;

internal sealed class AcceptOrganizationInvitationCommandHandler(
    OrganizationsDbContext _db,
    IUserInfoService _userInfoService,
    ICurrentUser _currentUser,
    IOrganizationAccessService _organizationAccess)
    : IRequestHandler<AcceptOrganizationInvitationCommand, AcceptOrganizationInvitationResult>
{
    private const OrganizationRole InvitedRole = OrganizationRole.Employee;

    public async ValueTask<AcceptOrganizationInvitationResult> Handle(
        AcceptOrganizationInvitationCommand request, CancellationToken cancellationToken)
    {
        var email = (_currentUser.Email ?? string.Empty).Trim().ToLowerInvariant();

        var invitation = await _db.OrganizationInvitations
            .FirstOrDefaultAsync(x => x.Id == request.InvitationId, cancellationToken);

        // Deliberately generic: don't reveal whether an invitation exists for another email.
        if (invitation is null || invitation.Email != email || invitation.Status != InvitationStatus.Pending
            || invitation.IsExpired() || !InvitationToken.Matches(invitation.TokenHash, request.Token))
            throw new OrganizationsDomainException("Invitation not found or no longer valid.");

        var userInfo = await _userInfoService.GetUserInfoAsync(cancellationToken);
        var organization = await _db.Organizations
            .Include(o => o.Memberships.Where(membership => membership.UserId == userInfo.UserId))
            .FirstOrDefaultAsync(o => o.Id == invitation.OrganizationId, cancellationToken);

        if (organization is null)
        {
            throw new OrganizationsDomainException("Invitation not found or no longer valid.");
        }

        var existingMembership = organization.Memberships.SingleOrDefault(item => item.UserId == userInfo.UserId);
        if (existingMembership is not null && existingMembership.Status != MembershipStatus.Active)
        {
            throw new OrganizationsDomainException("Invitation not found or no longer valid.");
        }

        organization.AddMember(userInfo.UserId, InvitedRole);
        invitation.Accept();

        await _db.SaveChangesAsync(cancellationToken);
        _organizationAccess.ClearCache(userInfo.UserId, organization.Id);
        _userInfoService.ClearCurrentUserCache();

        return new AcceptOrganizationInvitationResult(organization.Id, organization.Name,
            (existingMembership?.Role ?? InvitedRole).ToString());
    }

}
