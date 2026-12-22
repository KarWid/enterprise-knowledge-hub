using EnterpriseKnowledgeHub.BuildingBlocks.Application.Email;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;

internal static class InviteUserToOrganizationMapper
{
    internal static InviteUserToOrganizationResult MapToResult(
        OrganizationInvitation invitation,
        EmailDeliveryStatus deliveryStatus,
        string invitationPath) => new(
        invitation.Id,
        invitation.OrganizationId,
        invitation.Email,
        invitation.ExpiresAt,
        deliveryStatus,
        deliveryStatus == EmailDeliveryStatus.Simulated ? invitationPath : null);
}
