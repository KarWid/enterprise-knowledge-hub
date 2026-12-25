using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Contracts.Identity.GetMe;
using EnterpriseKnowledgeHub.Contracts.Organizations;
using EnterpriseKnowledgeHub.Modules.Identity.Domain;
using EnterpriseKnowledgeHub.Modules.Identity.Persistence;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static EnterpriseKnowledgeHub.IntegrationTests.AssertionMessages;

namespace EnterpriseKnowledgeHub.IntegrationTests.Authorization;

public sealed class MeEndpointTests : IAsyncLifetime
{
    private readonly SqliteConnection identityConnection = new("Data Source=:memory:");
    private readonly SqliteConnection organizationsConnection = new("Data Source=:memory:");
    private readonly ApiWebApplicationFactory rootFactory = new();
    private readonly WebApplicationFactory<Program> factory;
    private readonly ApplicationUser owner = ApplicationUser.Create("owner-id", "owner@example.com", "Owner");
    private readonly ApplicationUser invitee = ApplicationUser.Create("invitee-id", "invitee@example.com", "Invitee");
    private readonly Organization destination;
    private readonly Organization originalOrganization;

    public MeEndpointTests()
    {
        factory = CreateFactory(rootFactory, identityConnection, organizationsConnection);
        destination = CreateOrganization(owner.Id, OrganizationRole.OrganizationOwner);
        originalOrganization = CreateOrganization(invitee.Id, OrganizationRole.Employee);
    }

    public async Task InitializeAsync()
    {
        await identityConnection.OpenAsync();
        await organizationsConnection.OpenAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>().Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await rootFactory.DisposeAsync();
        await identityConnection.DisposeAsync();
        await organizationsConnection.DisposeAsync();
    }

    [Fact]
    public async Task GetMe_ReturnsPolicyResultsForEachMembershipRegardlessOfTheOrganizationHeader()
    {
        // Arrange
        var user = ApplicationUser.Create("current-user-external-id", "member@example.com", "Current Member");
        var ownerOrganization = CreateOrganization(user.Id, OrganizationRole.OrganizationOwner);
        var adminOrganization = CreateOrganization(user.Id, OrganizationRole.OrganizationAdmin);
        var knowledgeOrganization = CreateOrganization(user.Id, OrganizationRole.KnowledgeManager);
        var employeeOrganization = CreateOrganization(user.Id, OrganizationRole.Employee);
        var revokedOrganization = CreateOrganization(user.Id, OrganizationRole.OrganizationOwner);
        var unrelatedOrganization = CreateOrganization(Guid.NewGuid(), OrganizationRole.OrganizationOwner);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var organizations = scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>();
            
            identity.ApplicationUsers.Add(user);
            
            organizations.Organizations.AddRange(
                ownerOrganization, 
                adminOrganization, 
                knowledgeOrganization,
                employeeOrganization, 
                revokedOrganization, 
                unrelatedOrganization);

            organizations.Entry(revokedOrganization.Memberships.Single()).Property(item => item.Status).CurrentValue = MembershipStatus.Revoked;

            await identity.SaveChangesAsync();
            await organizations.SaveChangesAsync();
        }

        using var client = CreateClient(user);
        client.DefaultRequestHeaders.Add("X-Organization-Id", unrelatedOrganization.Id.ToString());

        // Act
        var response = await GetMeAsync(client);

        // Assert
        var memberships = response.Organizations.ToDictionary(item => item.Id);

        AssertWithMessage("The profile should include all four active memberships regardless of the Organization header.", () => Assert.Equal(4, memberships.Count));
        AssertWithMessage("A revoked membership should be excluded from the profile.", () => Assert.DoesNotContain(revokedOrganization.Id, memberships.Keys));
        AssertWithMessage("The header should not grant access to an Organization where the user has no membership.", () => Assert.DoesNotContain(unrelatedOrganization.Id, memberships.Keys));
        
        AssertWithMessage("Owners should be able to search, read and upload documents, view Organization usage and invite members.",
            () => Assert.Equivalent(new[] 
                { 
                    Policies.Knowledge.Search, 
                    Policies.Documents.Read, 
                    Policies.Documents.Upload,
                    Policies.Chat.OrganizationUsage, 
                    Policies.Organizations.Invite 
                },
                memberships[ownerOrganization.Id].AllowedPolicies, strict: true));
        
        AssertWithMessage("Admins should be able to search, read documents and view Organization usage.",
            () => Assert.Equivalent(new[] { Policies.Knowledge.Search, Policies.Documents.Read, Policies.Chat.OrganizationUsage },
                memberships[adminOrganization.Id].AllowedPolicies, strict: true));
        
        AssertWithMessage("Knowledge Managers should be able to search and read documents.",
            () => Assert.Equivalent(new[] { Policies.Knowledge.Search, Policies.Documents.Read },
                memberships[knowledgeOrganization.Id].AllowedPolicies, strict: true));
        
        AssertWithMessage("Employees should only have search access despite the owner claim in the test identity.",
            () => Assert.Equivalent(new[] { Policies.Knowledge.Search },
                memberships[employeeOrganization.Id].AllowedPolicies, strict: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvitationLink_JoinsFirstOrAdditionalOrganization(bool alreadyMember)
    {
        // Arrange
        var (url, request) = await ArrangeInvitationAsync(alreadyMember);
        using var client = CreateClient(invitee);
        var before = await GetMeAsync(client);
        
        var pending = AssertWithMessage("The invitee should see exactly one pending invitation.", () => Assert.Single(before.PendingInvitations));
        AssertWithMessage("The invitee should see the name of the inviting Organization.", () => Assert.Equal(destination.Name, pending.OrganizationName));
        AssertWithMessage("The invitee should have only their previous memberships before acceptance.", () => Assert.Equal(alreadyMember ? 1 : 0, before.Organizations.Count));
        AssertWithMessage("A pending invitation should not grant access to the inviting Organization.", () => Assert.DoesNotContain(before.Organizations, item => item.Id == destination.Id));

        // Act
        using var accepted = await client.PostAsJsonAsync(url, request);

        // Assert
        AssertWithMessage("The invited account should be able to accept its invitation.", () => Assert.Equal(HttpStatusCode.OK, accepted.StatusCode));
        
        var after = await GetMeAsync(client);
        AssertWithMessage("Acceptance should preserve the application user ID.", () => Assert.Equal(before.Id, after.Id));
        AssertWithMessage("Acceptance should add exactly one Organization membership.", () => Assert.Equal(before.Organizations.Count + 1, after.Organizations.Count));
        
        var membership = AssertWithMessage("The invitee should have one membership in the inviting Organization.", () => Assert.Single(after.Organizations, item => item.Id == destination.Id));
        AssertWithMessage("The new membership should have the default Employee role.", () => Assert.Equal("Employee", membership.Role.ToString()));
        AssertWithMessage("The accepted invitation should disappear from the pending list.", () => Assert.Empty(after.PendingInvitations));
        
        if (alreadyMember)
        {
            AssertWithMessage("Joining a second Organization should preserve the original membership.", () => Assert.Contains(after.Organizations, item => item.Id == originalOrganization.Id));
        }
    }

    [Fact]
    public async Task InvitationLink_RejectsAnotherAccountWithoutConsumingTheInvitation()
    {
        // Arrange
        var (url, request) = await ArrangeInvitationAsync();
        var otherUser = ApplicationUser.Create("other-id", "other@example.com", "Other User");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            identity.ApplicationUsers.Add(otherUser);

            await identity.SaveChangesAsync();
        }

        using var wrongAccount = CreateClient(otherUser);
        using var recipient = CreateClient(invitee);

        // Act
        using var rejected = await wrongAccount.PostAsJsonAsync(url, request);

        // Assert
        AssertWithMessage("A valid token should be rejected when the signed-in email differs from the invited email.", () => Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode));
        
        var otherProfile = await GetMeAsync(wrongAccount);
        AssertWithMessage("The other account should not gain membership in the inviting Organization.", () => Assert.DoesNotContain(otherProfile.Organizations, item => item.Id == destination.Id));

        using var accepted = await recipient.PostAsJsonAsync(url, request);
        AssertWithMessage("The intended recipient should still be able to use the invitation.", () => Assert.Equal(HttpStatusCode.OK, accepted.StatusCode));
    }

    [Fact]
    public async Task InvitationLink_RejectsReuseByTheRecipient()
    {
        // Arrange
        var (url, request) = await ArrangeInvitationAsync();
        using var recipient = CreateClient(invitee);
        using var accepted = await recipient.PostAsJsonAsync(url, request);
        AssertWithMessage("The first acceptance should succeed before the link is reused.", () => Assert.Equal(HttpStatusCode.OK, accepted.StatusCode));

        // Act
        using var replayed = await recipient.PostAsJsonAsync(url, request);

        // Assert
        AssertWithMessage("An accepted invitation should reject reuse even by the original recipient.", () => Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode));
    }

    private async Task<(string Url, AcceptOrganizationInvitationRequest Request)> ArrangeInvitationAsync(
        bool alreadyMember = false)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var identity = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var organizations = scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>();
            
            identity.ApplicationUsers.Add(owner);
            organizations.Organizations.Add(destination);
            
            if (alreadyMember)
            {
                identity.ApplicationUsers.Add(invitee);
                organizations.Organizations.Add(originalOrganization);
            }

            await identity.SaveChangesAsync();
            await organizations.SaveChangesAsync();
        }

        using var client = CreateClient(owner);
        client.DefaultRequestHeaders.Add("X-Organization-Id", destination.Id.ToString());

        using var created = await client.PostAsJsonAsync($"/api/organizations/{destination.Id}/invitations", new InviteUserRequest(invitee.Email));

        AssertWithMessage("The owner should be able to invite a user to the selected Organization.", () => Assert.Equal(HttpStatusCode.OK, created.StatusCode));
        
        var invitation = await AssertWithMessageAsync("The invitation response should contain the invitation details.",
            async () => Assert.IsType<OrganizationInvitationResponse>(
                await created.Content.ReadFromJsonAsync<OrganizationInvitationResponse>()));
        
        AssertWithMessage("The test host should simulate email delivery.", () => Assert.Equal("Simulated", invitation.DeliveryStatus));
        
        var previewPath = AssertWithMessage("The owner should receive a link to share when delivery is simulated.", () => Assert.IsType<string>(invitation.PreviewPath));
        var link = new Uri(client.BaseAddress!, previewPath);
        
        AssertWithMessage("The link should identify the invitation returned by the API.", () => Assert.Equal($"?invitation={invitation.Id:D}", link.Query));
        AssertWithMessage("The link should carry the acceptance token in its fragment.", () => Assert.StartsWith("#invitationToken=", link.Fragment));
        
        var token = link.Fragment.Split('=', 2)[1];

        return ($"/api/organizations/invitations/{invitation.Id}/accept", new AcceptOrganizationInvitationRequest(token));
    }

    private HttpClient CreateClient(ApplicationUser user)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Test-ExternalId", user.ExternalIdentityId);
        client.DefaultRequestHeaders.Add("X-Test-Email", user.Email);
        return client;
    }

    private static Task<CurrentUserResponse> GetMeAsync(HttpClient client)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };
        return AssertWithMessageAsync("The signed-in account should receive a profile from /api/me.",
            async () => Assert.IsType<CurrentUserResponse>(
                await client.GetFromJsonAsync<CurrentUserResponse>("/api/me", json)));
    }

    private static WebApplicationFactory<Program> CreateFactory(
        ApiWebApplicationFactory rootFactory,
        SqliteConnection identityConnection,
        SqliteConnection organizationsConnection)
    {
        return rootFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["DocumentUploadWorker:Enabled"] = "false",
                    ["DocumentTextExtractionWorker:Enabled"] = "false",
                    ["DocumentChunkingWorker:Enabled"] = "false",
                    ["DocumentEmbeddingWorker:Enabled"] = "false",
                    ["InvitationEmail:SimulationEnabled"] = "true"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<IdentityDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityDbContext>>();
                services.AddDbContext<IdentityDbContext>(options => options.UseSqlite(identityConnection));

                services.RemoveAll<DbContextOptions<OrganizationsDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<OrganizationsDbContext>>();
                services.AddDbContext<OrganizationsDbContext>(options => options.UseSqlite(organizationsConnection));

                services.AddAuthentication(TestAuthentication.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthentication>(TestAuthentication.SchemeName, _ => { });
            });
        });
    }

    private static Organization CreateOrganization(Guid userId, OrganizationRole role)
    {
        var organization = Organization.Create(role.ToString());
        organization.AddMember(userId, role);
        
        return organization;
    }

    private sealed class TestAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "MeEndpointTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity(
            [
                new Claim("http://schemas.microsoft.com/identity/claims/objectidentifier",
                    Request.Headers["X-Test-ExternalId"].ToString()),
                new Claim(ClaimTypes.Email, Request.Headers["X-Test-Email"].ToString()),
                new Claim("name", "Test Member"),
                new Claim(ClaimTypes.Role, nameof(OrganizationRole.OrganizationOwner))
            ], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
