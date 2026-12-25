namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;

public sealed record InvitationEmail(
    Guid InvitationId,
    string OrganizationName,
    string Recipient,
    string InvitationPath,
    DateTime ExpiresAt);
