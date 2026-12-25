using EmailDeliveryStatus = EnterpriseKnowledgeHub.BuildingBlocks.Application.Email.EmailDeliveryStatus;
using EnterpriseKnowledgeHub.Infrastructure.Email;
using EnterpriseKnowledgeHub.Infrastructure.Invitations;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;
using Microsoft.Extensions.Configuration;
using static EnterpriseKnowledgeHub.IntegrationTests.AssertionMessages;

namespace EnterpriseKnowledgeHub.IntegrationTests.Invitations;

public sealed class InvitationEmailSenderTests
{
    [Fact]
    public async Task SendAsync_PreparesAnEmailWithTheOrganizationAndConfiguredLink()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["InvitationEmail:WebOrigin"] = "https://hub.example.com" }).Build();

        var transport = new RecordingEmailProvider(EmailDeliveryStatus.Simulated);
        var sender = new InvitationEmailSender(transport, configuration);
        var invitation = CreateInvitation();

        // Act
        await sender.SendAsync(invitation, CancellationToken.None);

        // Assert
        var email = AssertWithMessage("One invitation should produce exactly one email.", () => Assert.Single(transport.Messages));
        AssertWithMessage("The delivery record should be traceable to the invitation ID.", () => Assert.Equal(invitation.InvitationId, email.CorrelationId));
        AssertWithMessage("The email should be addressed to the invited user.", () => Assert.Equal(invitation.Recipient, email.Recipient));
        AssertWithMessage("The subject should identify the application and the purpose of the email.", () => Assert.Equal("Invitation to Enterprise Knowledge Hub", email.Subject));
        AssertWithMessage("The recipient should see which Organization invited them.", () => Assert.Contains(invitation.OrganizationName, email.TextBody));
        AssertWithMessage("The email should show the invitation expiry in UTC.", () => Assert.Contains("2026-12-28 15:00:00Z", email.TextBody));
        
        AssertWithMessage("The link should use the configured web origin and preserve the invitation path and token.",
            () => Assert.Contains("https://hub.example.com" + invitation.InvitationPath, email.TextBody));
    }

    [Theory]
    [InlineData(EmailDeliveryStatus.Sent)]
    [InlineData(EmailDeliveryStatus.Simulated)]
    [InlineData(EmailDeliveryStatus.Failed)]
    public async Task SendAsync_ReturnsTheTransportOutcome(EmailDeliveryStatus expected)
    {
        // Arrange
        var transport = new RecordingEmailProvider(expected);
        var sender = new InvitationEmailSender(transport, new ConfigurationBuilder().Build());
        var invitation = CreateInvitation();

        // Act
        var result = await sender.SendAsync(invitation, CancellationToken.None);

        // Assert
        AssertWithMessage($"The sender should report the delivery status returned by the provider ({expected}).", () => Assert.Equal(expected, result));
    }

    private static InvitationEmail CreateInvitation()
    {
        var invitationId = Guid.NewGuid();
        
        return new InvitationEmail(
            invitationId, 
            "Acme", 
            "invitee@example.com",
            $"/?invitation={invitationId:D}#invitationToken=example-token",
            new DateTime(2026, 12, 28, 15, 0, 0, DateTimeKind.Utc));
    }

    private sealed class RecordingEmailProvider(EmailDeliveryStatus status) : IEmailProvider
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task<EmailDeliveryStatus> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(status);
        }
    }
}
