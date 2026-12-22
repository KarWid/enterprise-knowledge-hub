using System.Data;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;

internal sealed class InviteUserToOrganizationCommandHandler(
    OrganizationsDbContext db,
    IOrganizationAccessService organizationAccess,
    IInvitationEmailSender emailSender)
    : IRequestHandler<InviteUserToOrganizationCommand, InviteUserToOrganizationResult>
{
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);

    public async ValueTask<InviteUserToOrganizationResult> Handle(
        InviteUserToOrganizationCommand request, CancellationToken cancellationToken)
    {
        var membership = await organizationAccess.GetCurrentOrganizationMembershipAsync(cancellationToken);
        if (membership.OrganizationId != request.OrganizationId 
            || membership.Role != nameof(OrganizationRole.OrganizationOwner))
        {
            throw new OrganizationAccessDeniedException("Only owners can invite users to the selected Organization.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        var (token, tokenHash) = InvitationToken.Generate();

        var organizationName = await db.Organizations
            .Where(item => item.Id == membership.OrganizationId)
            .Select(item => item.Name)
            .SingleAsync(cancellationToken);

        var invitation = await SaveInvitationAsync(request, membership.UserId, email, tokenHash, cancellationToken);

        var path = $"/?invitation={invitation.Id:D}#invitationToken={token}";
        var deliveryStatus = await emailSender.SendAsync(
            new InvitationEmail(invitation.Id, organizationName, email, path, invitation.ExpiresAt), cancellationToken);

        return InviteUserToOrganizationMapper.MapToResult(invitation, deliveryStatus, path);
    }

    private async Task<OrganizationInvitation> SaveInvitationAsync(
        InviteUserToOrganizationCommand request,
        Guid ownerId,
        string email,
        string tokenHash,
        CancellationToken cancellationToken)
    {
        // Keep the lookup and write in one transaction.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var now = DateTime.UtcNow;
        var expiresAt = now.Add(InvitationLifetime);

        var invitation = await db.OrganizationInvitations
            .Where(item => item.OrganizationId == request.OrganizationId 
                    && item.Email == email
                    && item.Status == InvitationStatus.Pending && item.ExpiresAt > now)
            .OrderByDescending(item => item.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (invitation is null)
        {
            invitation = OrganizationInvitation.Create(request.OrganizationId, email, tokenHash, ownerId, expiresAt);
            db.OrganizationInvitations.Add(invitation);
        }
        else if (request.ResendInvitation)
        {
            invitation.RefreshToken(tokenHash, expiresAt);
        }
        else
        {
            throw new OrganizationsDomainException("An invitation for this email is already pending.");
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return invitation;
    }
}
