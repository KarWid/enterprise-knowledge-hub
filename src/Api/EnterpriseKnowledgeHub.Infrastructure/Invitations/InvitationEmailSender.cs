using System.Globalization;
using EmailDeliveryStatus = EnterpriseKnowledgeHub.BuildingBlocks.Application.Email.EmailDeliveryStatus;
using EnterpriseKnowledgeHub.Infrastructure.Email;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;
using Microsoft.Extensions.Configuration;

namespace EnterpriseKnowledgeHub.Infrastructure.Invitations;

internal sealed class InvitationEmailSender(
    IEmailProvider emailProvider,
    IConfiguration configuration) : IInvitationEmailSender
{
    public Task<EmailDeliveryStatus> SendAsync(InvitationEmail email, CancellationToken cancellationToken)
    {
        var invitationLink = BuildInvitationLink(email.InvitationPath);
        var expiresAt = email.ExpiresAt.ToString("u", CultureInfo.InvariantCulture);
        var message = new EmailMessage(
            email.InvitationId,
            email.Recipient,
            "Invitation to Enterprise Knowledge Hub",
            $"""
            You have been invited to join {email.OrganizationName}.

            Sign in with {email.Recipient} to accept the invitation:
            {invitationLink}

            This invitation expires at {expiresAt}.
            """);

        return emailProvider.SendAsync(message, cancellationToken);
    }

    private string BuildInvitationLink(string invitationPath)
    {
        var origin = configuration["InvitationEmail:WebOrigin"];
        if (string.IsNullOrWhiteSpace(origin))
        {
            return invitationPath;
        }

        if (!Uri.TryCreate(origin, UriKind.Absolute, out var webOrigin)
            || (webOrigin.Scheme != Uri.UriSchemeHttps && webOrigin.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(webOrigin.UserInfo))
        {
            throw new InvalidOperationException("InvitationEmail:WebOrigin must be a public HTTP or HTTPS origin.");
        }

        return new Uri(webOrigin, invitationPath).AbsoluteUri;
    }
}
