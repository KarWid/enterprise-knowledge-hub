using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;

public sealed record InviteUserToOrganizationCommand(
    Guid OrganizationId,
    string Email,
    bool ResendInvitation = false) : IRequest<InviteUserToOrganizationResult>;
