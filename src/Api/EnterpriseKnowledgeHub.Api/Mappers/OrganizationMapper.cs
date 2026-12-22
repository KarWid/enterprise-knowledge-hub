using EnterpriseKnowledgeHub.Contracts.Organizations;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;

namespace EnterpriseKnowledgeHub.Api.Mappers;

internal static class OrganizationMapper
{
    internal static OrganizationInvitationResponse MapToOrganizationInvitationResponse(
        InviteUserToOrganizationResult invitation) => new(
        invitation.Id,
        invitation.OrganizationId,
        invitation.Email,
        invitation.ExpiresAt,
        invitation.DeliveryStatus.ToString(),
        invitation.PreviewPath);
}
