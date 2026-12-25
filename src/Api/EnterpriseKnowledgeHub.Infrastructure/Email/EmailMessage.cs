namespace EnterpriseKnowledgeHub.Infrastructure.Email;

internal sealed record EmailMessage(Guid CorrelationId, string Recipient, string Subject, string TextBody);
