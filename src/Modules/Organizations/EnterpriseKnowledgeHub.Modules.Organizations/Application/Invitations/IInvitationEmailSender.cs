using EnterpriseKnowledgeHub.BuildingBlocks.Application.Email;

namespace EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;

public interface IInvitationEmailSender
{
    Task<EmailDeliveryStatus> SendAsync(InvitationEmail email, CancellationToken cancellationToken);
}
