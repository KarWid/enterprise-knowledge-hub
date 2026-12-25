using System.Security.Cryptography;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.AcceptOrganizationInvitation;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using EnterpriseKnowledgeHub.UnitTests.Organizations.Fakes;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.UnitTests.Organizations.Application.Invitations.AcceptOrganizationInvitation;

public class AcceptOrganizationInvitationCommandHandlerTests
{
    private static readonly string Token = new('1', 64);
    private static readonly string TokenHash = Convert.ToHexString(SHA256.HashData(Convert.FromHexString(Token)));

    private static OrganizationsDbContext CreateDbContext(string databaseName)
    {
        var options = new DbContextOptionsBuilder<OrganizationsDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new OrganizationsDbContext(options);
    }

    [Fact]
    public async Task Handle_WhenInvitationValidAndEmailMatches_AddsMembershipAndAcceptsInvitation()
    {
        // Arrange
        var databaseName = Guid.NewGuid().ToString();
        Guid organizationId;
        Guid invitationId;

        using (var seedDb = CreateDbContext(databaseName))
        {
            var organization = Organization.Create("Acme Corp");
            seedDb.Organizations.Add(organization);

            var invitation = OrganizationInvitation.Create(organization.Id, "user@example.com", TokenHash, Guid.NewGuid(), DateTime.UtcNow.AddDays(7));
            seedDb.OrganizationInvitations.Add(invitation);
            await seedDb.SaveChangesAsync();

            organizationId = organization.Id;
            invitationId = invitation.Id;
        }

        var userId = Guid.NewGuid();

        // Use a fresh DbContext (same in-memory store) so the handler queries load untracked entities,
        // matching how a real request-scoped DbContext behaves.
        var access = new FakeOrganizationAccessService(null);
        using var db = CreateDbContext(databaseName);
        var handler = new AcceptOrganizationInvitationCommandHandler(
            db,
            new FakeUserInfoService(new FakeUserInfo(userId)),
            new FakeCurrentUser { Email = "User@Example.com" }, access);

        // Act
        var result = await handler.Handle(new AcceptOrganizationInvitationCommand(invitationId, Token), CancellationToken.None);

        // Assert
        Assert.True(result.OrganizationId == organizationId, $"Acceptance should return the inviting Organization {organizationId}, but returned {result.OrganizationId}.");
        Assert.True(result.Role == "Employee", $"The default role should be Employee, but was {result.Role}.");
        
        using var assertDb = CreateDbContext(databaseName);
        var persistedOrg = await assertDb.Organizations.Include(o => o.Memberships).SingleAsync();
        
        Assert.True(persistedOrg.Memberships.Count == 1, $"Acceptance should persist one membership, but found {persistedOrg.Memberships.Count}.");
        
        var membership = persistedOrg.Memberships.Single();
        Assert.True(membership.UserId == userId, $"The membership should belong to the invitee {userId}, but belongs to {membership.UserId}.");
        Assert.True(membership.Role == OrganizationRole.Employee, $"The stored membership should have the Employee role, but had {membership.Role}.");

        var persistedInvitation = await assertDb.OrganizationInvitations.SingleAsync();

        Assert.True(persistedInvitation.Status == InvitationStatus.Accepted, $"The invitation should be marked as Accepted, but was {persistedInvitation.Status}.");
        Assert.True(access.ClearCacheCallCount == 1, $"Acceptance should invalidate the membership cache once, but did so {access.ClearCacheCallCount} times.");
    }

    // Security-critical: must not reveal or accept an invitation addressed to a different email.
    [Fact]
    public async Task Handle_WhenInvitationEmailDoesNotMatchCurrentUser_ThrowsOrganizationsDomainException()
    {
        // Arrange
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var organization = Organization.Create("Acme Corp");
        db.Organizations.Add(organization);

        var invitation = OrganizationInvitation.Create(organization.Id, "invited@example.com", TokenHash, Guid.NewGuid(), DateTime.UtcNow.AddDays(7));
        db.OrganizationInvitations.Add(invitation);
        await db.SaveChangesAsync();

        var handler = new AcceptOrganizationInvitationCommandHandler(
            db,
            new FakeUserInfoService(new FakeUserInfo(Guid.NewGuid())),
            new FakeCurrentUser { Email = "someone-else@example.com" }, new FakeOrganizationAccessService(null));

        // Act
        var exception = await Record.ExceptionAsync(
            () => handler.Handle(new AcceptOrganizationInvitationCommand(invitation.Id, Token), CancellationToken.None).AsTask());

        // Assert
        AssertRejected(exception, "A valid token should not grant access to an account with a different email.");
    }

    [Fact]
    public async Task Handle_WhenInvitationDoesNotExist_ThrowsOrganizationsDomainException()
    {
        // Arrange
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var handler = new AcceptOrganizationInvitationCommandHandler(
            db,
            new FakeUserInfoService(new FakeUserInfo(Guid.NewGuid())),
            new FakeCurrentUser { Email = "user@example.com" }, new FakeOrganizationAccessService(null));

        // Act
        var exception = await Record.ExceptionAsync(
            () => handler.Handle(new AcceptOrganizationInvitationCommand(Guid.NewGuid(), Token), CancellationToken.None).AsTask());

        // Assert
        AssertRejected(exception, "An unknown invitation ID should be rejected.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_RejectsAnExpiredInvitationOrAnIncorrectToken(bool expired)
    {
        // Arrange
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var organization = Organization.Create("Acme Corp");
        var invitation = OrganizationInvitation.Create(
            organization.Id, "user@example.com", TokenHash, Guid.NewGuid(), DateTime.UtcNow.AddDays(7));
        
        db.Organizations.Add(organization);
        db.OrganizationInvitations.Add(invitation);
        
        if (expired)
        {
            db.Entry(invitation).Property(item => item.ExpiresAt).CurrentValue = DateTime.UtcNow.AddDays(-1);
        }
        
        await db.SaveChangesAsync();

        var access = new FakeOrganizationAccessService(null);
        var handler = new AcceptOrganizationInvitationCommandHandler(
            db, 
            new FakeUserInfoService(new FakeUserInfo(Guid.NewGuid())),
            new FakeCurrentUser { Email = "user@example.com" }, 
            access);

        var attempt = new AcceptOrganizationInvitationCommand(invitation.Id, expired ? Token : new string('2', 64));

        // Act
        var exception = await Record.ExceptionAsync(() => handler.Handle(attempt, CancellationToken.None).AsTask());

        // Assert
        AssertRejected(exception, expired
            ? "An expired invitation should be rejected even with the correct token."
            : "An unexpired invitation should be rejected when the token is incorrect.");

        Assert.True(organization.Memberships.Count == 0, "A rejected invitation should not create a membership.");
        Assert.True(invitation.Status == InvitationStatus.Pending, $"A rejected attempt should leave the invitation Pending, but it was {invitation.Status}.");
        Assert.True(access.ClearCacheCallCount == 0, "A rejected attempt should not invalidate the membership cache.");
    }

    [Fact]
    public async Task Handle_WhenInvitationAlreadyAccepted_ThrowsOrganizationsDomainException()
    {
        // Arrange
        using var db = CreateDbContext(Guid.NewGuid().ToString());
        var organization = Organization.Create("Acme Corp");
        db.Organizations.Add(organization);
        var invitation = OrganizationInvitation.Create(
            organization.Id, "user@example.com", TokenHash, Guid.NewGuid(), DateTime.UtcNow.AddDays(7));

        invitation.Accept();
        db.OrganizationInvitations.Add(invitation);
        await db.SaveChangesAsync();

        var handler = new AcceptOrganizationInvitationCommandHandler(
            db,
            new FakeUserInfoService(new FakeUserInfo(Guid.NewGuid())),
            new FakeCurrentUser { Email = "user@example.com" }, 
            new FakeOrganizationAccessService(null));

        // Act
        var exception = await Record.ExceptionAsync(
            () => handler.Handle(new AcceptOrganizationInvitationCommand(invitation.Id, Token), CancellationToken.None).AsTask());

        // Assert
        AssertRejected(exception, "An accepted invitation should not be reusable by the original recipient.");
    }

    private static void AssertRejected(Exception? exception, string message)
    {
        Assert.True(
            exception?.GetType() == typeof(OrganizationsDomainException),
            $"{message} Expected OrganizationsDomainException, got {exception?.GetType().Name ?? "no exception"}.");
    }
}
