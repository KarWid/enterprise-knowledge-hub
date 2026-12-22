using EnterpriseKnowledgeHub.BuildingBlocks.Application.Email;

namespace EnterpriseKnowledgeHub.Infrastructure.Email;

internal interface IEmailProvider
{
    Task<EmailDeliveryStatus> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
