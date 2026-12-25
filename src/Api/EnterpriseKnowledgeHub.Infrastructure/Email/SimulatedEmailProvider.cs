using EnterpriseKnowledgeHub.BuildingBlocks.Application.Email;
using Microsoft.Extensions.Logging;

namespace EnterpriseKnowledgeHub.Infrastructure.Email;

internal sealed class SimulatedEmailProvider(
    bool simulationEnabled,
    ILogger<SimulatedEmailProvider> logger) : IEmailProvider
{
    public Task<EmailDeliveryStatus> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!simulationEnabled)
        {
            logger.LogWarning("Email delivery is unavailable for {CorrelationId}.", message.CorrelationId);
            return Task.FromResult(EmailDeliveryStatus.Failed);
        }

        logger.LogInformation("Simulated email delivery for {CorrelationId}.", message.CorrelationId);
        return Task.FromResult(EmailDeliveryStatus.Simulated);
    }
}
