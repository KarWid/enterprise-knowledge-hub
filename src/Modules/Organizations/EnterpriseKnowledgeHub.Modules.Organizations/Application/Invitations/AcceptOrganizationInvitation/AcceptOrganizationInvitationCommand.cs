using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.AcceptOrganizationInvitation;

public sealed record AcceptOrganizationInvitationCommand(Guid InvitationId, string Token)
    : IRequest<AcceptOrganizationInvitationResult>;
