using System.Data.Common;
using System.Security.Claims;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.IntegrationTests.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.IntegrationTests.Retrieval;

internal sealed class RetrievalTestHost : IDisposable
{
    private readonly ApiWebApplicationFactory factory = new();
    private readonly SqliteConnection organizationsConnection = new("Data Source=:memory:");
    private readonly WebApplicationFactory<Program> application;
    private readonly KnowledgeQueryCounter queryCounter = new();
    private readonly Guid userId = Guid.NewGuid();

    public EmbeddingTestDatabase Embeddings { get; } = new();
    public QuestionEmbeddingProvider QuestionProvider { get; } = new();
    public int KnowledgeQueries => queryCounter.Reads;

    public RetrievalTestHost(bool embeddingsEnabled = true, Action<IServiceCollection>? configureServices = null)
    {
        Embeddings.Options.Enabled = embeddingsEnabled;
        organizationsConnection.Open();
        application = factory.WithWebHostBuilder(builder =>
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
                services.RemoveAll<DbContextOptions<KnowledgeDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<KnowledgeDbContext>>();
                services.AddDbContext<KnowledgeDbContext>(options =>
                {
                    Embeddings.Database.ConfigureOptions(options);
                    options.AddInterceptors(queryCounter);
                });

                services.RemoveAll<DbContextOptions<OrganizationsDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<OrganizationsDbContext>>();
                services.AddDbContext<OrganizationsDbContext>(options => options.UseSqlite(organizationsConnection));
                services.RemoveAll<IUserInfoService>();
                services.AddSingleton<IUserInfoService>(new TestUserInfo(userId));
                services.AddSingleton(Options.Create(Embeddings.Options));
                services.AddSingleton<TimeProvider>(Embeddings.Database.Clock);

                if (embeddingsEnabled)
                {
                    services.RemoveAll<IEmbeddingProvider>();
                    services.AddSingleton<IEmbeddingProvider>(QuestionProvider);
                }

                configureServices?.Invoke(services);
            });
        });
    }

    public HttpClient CreateClient() => application.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    public async Task<Guid> AddOrganizationAsync(string name, OrganizationRole? role)
    {
        await using var scope = application.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrganizationsDbContext>();
        await db.Database.EnsureCreatedAsync();
        var organization = Organization.Create(name);
        if (role is { } memberRole)
        {
            organization.AddMember(userId, memberRole);
        }

        db.Organizations.Add(organization);
        await db.SaveChangesAsync();
        return organization.Id;
    }

    public async Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        Guid? organizationId,
        string question,
        int limit = IKnowledgeRetriever.DefaultLimit,
        bool authenticated = true)
    {
        await using var scope = application.Services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var identity = authenticated
            // An owner claim cannot override the role on the selected Organization membership.
            ? new ClaimsIdentity([new Claim(ClaimTypes.Role, "OrganizationOwner")], "Test")
            : new ClaimsIdentity();
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        if (organizationId is { } id)
        {
            context.Request.Headers["X-Organization-Id"] = id.ToString();
        }

        accessor.HttpContext = context;
        try
        {
            var retriever = scope.ServiceProvider.GetRequiredService<IKnowledgeRetriever>();
            return await retriever.SearchAsync(question, CancellationToken.None, limit);
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    public void Dispose()
    {
        factory.Dispose();
        organizationsConnection.Dispose();
        Embeddings.Dispose();
    }

    private sealed record TestUserInfo(Guid UserId) : IUserInfo, IUserInfoService
    {
        public IReadOnlyCollection<Guid>? OrganizationIds => null;
        public Task<IUserInfo> GetUserInfoAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IUserInfo>(this);
    }

    private sealed class KnowledgeQueryCounter : DbCommandInterceptor
    {
        public int Reads { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Reads++;
            return new(result);
        }
    }
}

internal sealed class QuestionEmbeddingProvider : IEmbeddingProvider
{
    public List<string> Inputs { get; } = [];
    public Func<Task>? BeforeResponse { get; set; }
    public IReadOnlyList<IndexedEmbedding> Vectors { get; set; } = [new(0, Vector(1, 0))];

    public Task ValidateDeploymentAsync(CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Question retrieval must not check deployment metadata.");

    public async Task<EmbeddingBatchResult> GenerateAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken)
    {
        Inputs.Add(Assert.Single(inputs));
        if (BeforeResponse is not null)
        {
            await BeforeResponse();
        }

        return new EmbeddingBatchResult(Vectors, 17, "fake-question-request");
    }

    public static ReadOnlyMemory<float> Vector(float first, float second)
    {
        var vector = new float[1536];
        vector[0] = first;
        vector[1] = second;
        return vector;
    }
}
