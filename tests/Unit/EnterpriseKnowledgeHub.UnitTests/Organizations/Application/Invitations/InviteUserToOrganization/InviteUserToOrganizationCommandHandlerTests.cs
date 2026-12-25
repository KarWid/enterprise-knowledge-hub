using EnterpriseKnowledgeHub.BuildingBlocks.Application.Email;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Authorization.AuthorizationAccess;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using EnterpriseKnowledgeHub.UnitTests.Organizations.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EnterpriseKnowledgeHub.UnitTests.Organizations.Application.Invitations.InviteUserToOrganization;

public class InviteUserToOrganizationCommandHandlerTests
{
    [Theory]
    [InlineData(OrganizationRole.Employee, true)]
    [InlineData(OrganizationRole.OrganizationOwner, false)]
    public async Task Handle_RequiresOwnerMembershipInTheTargetOrganization(OrganizationRole role, bool sameOrganization)
    {
        // Arrange
        using var db = CreateDbContext();
        var sender = new TestInvitationEmailSender();

        var organizationId = Guid.NewGuid();
        var handler = CreateHandler(db, sender, organizationId, role);

        var targetId = sameOrganization ? organizationId : Guid.NewGuid();
        var request = new InviteUserToOrganizationCommand(targetId, "new@example.com");

        // Act
        var exception = await Record.ExceptionAsync(() => handler.Handle(request, CancellationToken.None).AsTask());

        // Assert
        Assert.True(exception?.GetType() == typeof(OrganizationAccessDeniedException),
            $"Only an owner of the target Organization can invite members. Role: {role}, same Organization: {sameOrganization}. " +
            $"Expected OrganizationAccessDeniedException, got {exception?.GetType().Name ?? "no exception"}.");

        Assert.True(sender.Messages.Count == 0, "A denied request should not send an invitation email.");
        Assert.True(!db.OrganizationInvitations.Any(), "A denied request should not persist an invitation.");
    }

    [Fact]
    public async Task Handle_WhenValid_PersistsInvitationAndReturnsLinkForSimulatedDelivery()
    {
        // Arrange
        using var db = CreateDbContext();
        var organization = Organization.Create("Acme Corp");
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();

        var sender = new TestInvitationEmailSender();
        var handler = CreateHandler(db, sender, organization.Id);
        var request = new InviteUserToOrganizationCommand(organization.Id, "New@Example.com");

        // Act
        var result = await handler.Handle(request, CancellationToken.None);

        // Assert
        var stored = await db.OrganizationInvitations.SingleAsync();

        Assert.True(stored.Status == InvitationStatus.Pending, $"A new invitation should be Pending until accepted, but was {stored.Status}.");
        Assert.True(stored.Email == "new@example.com", $"The stored email should be lowercase, but was {stored.Email}.");
        Assert.True(stored.Id == result.Id, "The result should identify the persisted invitation.");
        Assert.True(result.DeliveryStatus == EmailDeliveryStatus.Simulated, $"The result should report simulated delivery, but was {result.DeliveryStatus}.");
        Assert.True(sender.Messages.Count == 1, $"One invitation should produce one email, but found {sender.Messages.Count}.");

        var email = sender.Messages.Single();
        Assert.True(organization.Name == email.OrganizationName, "The email should name the inviting Organization.");
        Assert.True(email.InvitationPath == result.PreviewPath, "The preview should contain the link prepared for the recipient.");
        Assert.True(email.InvitationPath.Contains(stored.Id.ToString()), "The link should identify the persisted invitation.");
        Assert.True(!email.InvitationPath.Contains(stored.TokenHash), "The link should not expose the stored token hash.");
    }

    [Fact]
    public async Task Handle_WhenDeliveryFails_ResendingReusesTheInvitationAndRotatesTheLink()
    {
        // Arrange
        using var db = CreateDbContext();
        var organization = Organization.Create("Acme Corp");
        db.Organizations.Add(organization);
        await db.SaveChangesAsync();

        var sender = new TestInvitationEmailSender { DeliveryStatus = EmailDeliveryStatus.Failed };
        var handler = CreateHandler(db, sender, organization.Id);
        var firstRequest = new InviteUserToOrganizationCommand(organization.Id, "new@example.com");
        // Act — the initial delivery fails.
        var firstResult = await handler.Handle(firstRequest, CancellationToken.None);

        // Assert
        Assert.True(sender.Messages.Count == 1, "The initial request should attempt delivery exactly once.");
        
        var firstEmail = sender.Messages.Single();
        Assert.True(firstResult.DeliveryStatus == EmailDeliveryStatus.Failed, $"The result should report failed delivery, but was {firstResult.DeliveryStatus}.");
        Assert.True(firstResult.PreviewPath is null, "A failed delivery should not expose a preview link.");

        // Act — the owner repeats the request without asking to resend.
        var duplicate = await Record.ExceptionAsync(() => handler.Handle(firstRequest, CancellationToken.None).AsTask());

        // Assert
        Assert.True(duplicate?.GetType() == typeof(OrganizationsDomainException),
            $"A pending invitation should block duplicate creation. Expected OrganizationsDomainException, got {duplicate?.GetType().Name ?? "no exception"}.");

        // Act — the owner explicitly requests a resend.
        sender.DeliveryStatus = EmailDeliveryStatus.Simulated;
        var retry = await handler.Handle(firstRequest with { ResendInvitation = true }, CancellationToken.None);

        // Assert
        Assert.True(await db.OrganizationInvitations.CountAsync() == 1, "Resending should leave exactly one invitation in storage.");
        Assert.True(firstResult.Id == retry.Id, "Resending should reuse the original invitation ID.");
        Assert.True(retry.PreviewPath is not null && retry.PreviewPath != firstEmail.InvitationPath, "A successful simulated resend should return a new link that differs from the original.");
    }

    private static InviteUserToOrganizationCommandHandler CreateHandler(
        OrganizationsDbContext db, TestInvitationEmailSender sender, Guid organizationId,
        OrganizationRole role = OrganizationRole.OrganizationOwner)
    {
        var membership = new OrganizationMembership(Guid.NewGuid(), organizationId, Guid.NewGuid(), role.ToString());
        return new InviteUserToOrganizationCommandHandler(db, new FakeOrganizationAccessService(membership), sender);
    }

    private static OrganizationsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<OrganizationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new OrganizationsDbContext(options);
    }

    private sealed class TestInvitationEmailSender : IInvitationEmailSender
    {
        public EmailDeliveryStatus DeliveryStatus { get; set; } = EmailDeliveryStatus.Simulated;
        public List<InvitationEmail> Messages { get; } = [];

        public Task<EmailDeliveryStatus> SendAsync(InvitationEmail email, CancellationToken cancellationToken)
        {
            Messages.Add(email);
            return Task.FromResult(DeliveryStatus);
        }
    }
}
