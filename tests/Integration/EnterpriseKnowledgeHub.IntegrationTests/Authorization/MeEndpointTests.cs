using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Contracts.Identity.GetMe;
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

namespace EnterpriseKnowledgeHub.IntegrationTests.Authorization;

public sealed class MeEndpointTests
{
    private const string ExternalUserId = "current-user-external-id";

    [Fact]
    public async Task GetMe_ReturnsPolicyResultsForEachMembershipRegardlessOfTheOrganizationHeader()
    {
        await using var identityConnection = new SqliteConnection("Data Source=:memory:");
        await using var organizationsConnection = new SqliteConnection("Data Source=:memory:");
        await identityConnection.OpenAsync();
        await organizationsConnection.OpenAsync();

        using var rootFactory = new ApiWebApplicationFactory();
        using var factory = rootFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["DocumentUploadWorker:Enabled"] = "false",
                    ["DocumentTextExtractionWorker:Enabled"] = "false",
                    ["DocumentChunkingWorker:Enabled"] = "false",
                    ["DocumentEmbeddingWorker:Enabled"] = "false"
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

        var user = ApplicationUser.Create(ExternalUserId, "member@example.com", "Current Member");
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
            await identity.Database.EnsureCreatedAsync();
            await organizations.Database.EnsureCreatedAsync();
            identity.ApplicationUsers.Add(user);
            organizations.Organizations.AddRange(ownerOrganization, adminOrganization, knowledgeOrganization,
                employeeOrganization, revokedOrganization, unrelatedOrganization);
            organizations.Entry(revokedOrganization.Memberships.Single()).Property(item => item.Status).CurrentValue =
                MembershipStatus.Revoked;
            await identity.SaveChangesAsync();
            await organizations.SaveChangesAsync();
        }

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add("X-Organization-Id", unrelatedOrganization.Id.ToString());
        var response = await client.GetFromJsonAsync<CurrentUserResponse>("/api/me", new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        });

        Assert.NotNull(response);
        var memberships = response.Organizations.ToDictionary(item => item.Id);
        Assert.Equal(4, memberships.Count);
        Assert.DoesNotContain(revokedOrganization.Id, memberships.Keys);
        Assert.DoesNotContain(unrelatedOrganization.Id, memberships.Keys);
        Assert.Equivalent(new[] { Policies.Knowledge.Search, Policies.Documents.Read, Policies.Documents.Upload, Policies.Chat.OrganizationUsage },
            memberships[ownerOrganization.Id].AllowedPolicies, strict: true);
        Assert.Equivalent(new[] { Policies.Knowledge.Search, Policies.Documents.Read, Policies.Chat.OrganizationUsage },
            memberships[adminOrganization.Id].AllowedPolicies, strict: true);
        Assert.Equivalent(new[] { Policies.Knowledge.Search, Policies.Documents.Read },
            memberships[knowledgeOrganization.Id].AllowedPolicies, strict: true);
        Assert.Equivalent(new[] { Policies.Knowledge.Search },
            memberships[employeeOrganization.Id].AllowedPolicies, strict: true);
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
                new Claim("http://schemas.microsoft.com/identity/claims/objectidentifier", ExternalUserId),
                new Claim(ClaimTypes.Role, nameof(OrganizationRole.OrganizationOwner))
            ], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
