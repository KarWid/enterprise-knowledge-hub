using EnterpriseKnowledgeHub.Infrastructure.Embeddings;
using EnterpriseKnowledgeHub.IntegrationTests.Documents;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

internal sealed class EmbeddingTestDatabase : IDisposable
{
    public UploadTestDatabase Database { get; } = new();
    public EmbeddingOptions Options { get; } = new()
    {
        Enabled = true,
        Endpoint = "https://test.openai.azure.com",
        DeploymentName = "embedding-small",
        ResourceId = "/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test",
        TokensPerMinute = 1_000_000,
        RequestsPerMinute = 1000
    };
    public DocumentEmbeddingWorkerOptions WorkerOptions { get; } = new() { Concurrency = 1, MaxAttempts = 3 };
    public EmbeddingInputBuilder Builder { get; }
    public FakeEmbeddingProvider Provider { get; } = new();

    public EmbeddingTestDatabase()
    {
        Builder = new(new EmbeddingTokenizer(Microsoft.Extensions.Options.Options.Create(Options)));
    }

    public IEmbeddingJobStore Store(KnowledgeDbContext db) => new EmbeddingJobStore(
        db,
        Microsoft.Extensions.Options.Options.Create(Options),
        Microsoft.Extensions.Options.Options.Create(WorkerOptions),
        Database.Clock,
        NullLogger<EmbeddingJobStore>.Instance);

    public IEmbeddingJobScheduler Scheduler(KnowledgeDbContext db) => new EmbeddingJobScheduler(
        db,
        Microsoft.Extensions.Options.Options.Create(Options),
        Microsoft.Extensions.Options.Options.Create(WorkerOptions),
        Database.Clock);

    public async Task<DocumentChunkingJob> SeedAsync(int chunks = 200, Guid? organizationId = null, string name = "notes.md")
    {
        await using var db = Database.CreateContext();
        var document = await DocumentChunkingTests.SeedExtractionAsync(db, name: name, organizationId: organizationId);
        var extraction = await db.DocumentTextExtractions.SingleAsync(x => x.DocumentId == document.Id);
        var now = Database.Clock.GetUtcNow().UtcDateTime;

        // Start with a published chunk set so the tests can exercise the embedding stage directly.
        var set = new DocumentChunkingJob
        {
            OrganizationId = document.OrganizationId,
            DocumentId = document.Id,
            ExtractionId = extraction.Id,
            SourceETag = document.ValidatedETag!,
            FormatId = extraction.FormatId,
            ChunkerVersion = "test",
            ConfigurationKey = Guid.NewGuid().ToString("N"),
            DocumentTitle = document.Name,
            Status = DocumentChunkingStatus.Completed,
            ChunkCount = chunks,
            CreatedAt = now,
            CompletedAt = now
        };
        db.DocumentChunkingJobs.Add(set);
        db.DocumentChunks.AddRange(Enumerable.Range(0, chunks).Select(ordinal => new DocumentChunk
        {
            OrganizationId = set.OrganizationId,
            DocumentId = set.DocumentId,
            ChunkingId = set.Id,
            Ordinal = ordinal,
            Content = $"Chunk {ordinal}",
            HeadingPath = "Handbook",
            TokenCount = 3
        }));
        await db.SaveChangesAsync();
        await Scheduler(db).ScheduleCompletedAsync(set.Id, CancellationToken.None);
        return set;
    }

    public ServiceProvider Services(params IInterceptor[] interceptors)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(Options));
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(WorkerOptions));
        services.AddSingleton<TimeProvider>(Database.Clock);
        services.AddSingleton(Builder);
        services.AddSingleton<IEmbeddingProvider>(Provider);
        services.AddScoped(_ => new KnowledgeDbContext(Database.Configure(new DbContextOptionsBuilder<KnowledgeDbContext>())
            .AddInterceptors(interceptors).Options));
        services.AddScoped<IEmbeddingJobStore, EmbeddingJobStore>();
        services.AddScoped<IEmbeddingJobScheduler, EmbeddingJobScheduler>();
        services.AddScoped<DocumentEmbeddingProcessor>();
        services.AddSingleton<DocumentEmbeddingWorker>();
        return services.BuildServiceProvider();
    }

    public async Task RunAsync(params IInterceptor[] interceptors)
    {
        using var services = Services(interceptors);
        await services.GetRequiredService<DocumentEmbeddingWorker>().RunUntilIdleAsync(CancellationToken.None);
    }

    public void Dispose() => Database.Dispose();
}

internal sealed class FakeEmbeddingProvider : IEmbeddingProvider
{
    public List<IReadOnlyList<string>> Calls { get; } = [];
    public Func<int, CancellationToken, Task>? BeforeResponse { get; set; }
    public Func<IReadOnlyList<IndexedEmbedding>, IReadOnlyList<IndexedEmbedding>>? Transform { get; set; }
    public int? FailOnCall { get; set; }
    public long? ReportedInputTokens { get; set; } = 37;
    public bool Transient { get; set; } = true;
    public TimeSpan? RetryAfter { get; set; }
    public EmbeddingDeploymentException? DeploymentFailure { get; set; }
    public int DeploymentValidationCount { get; private set; }

    public Task ValidateDeploymentAsync(CancellationToken ct)
    {
        DeploymentValidationCount++;
        return DeploymentFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

    public async Task<EmbeddingBatchResult> GenerateAsync(IReadOnlyList<string> inputs, CancellationToken ct)
    {
        Calls.Add(inputs.ToArray());
        if (BeforeResponse is not null)
        {
            await BeforeResponse(Calls.Count, ct);
        }

        if (Calls.Count == FailOnCall)
        {
            throw new EmbeddingException("fake_provider_failure", Transient, RetryAfter);
        }

        // The first coordinate identifies the chunk. Reverse the results to exercise index-based mapping.
        var vectors = inputs.Select((text, index) =>
        {
            var vector = new float[1536];
            var ordinal = int.Parse(text[(text.LastIndexOf(' ') + 1)..]);
            vector[0] = ordinal + 1;
            return new IndexedEmbedding(index, vector);
        }).Reverse().ToArray();

        return new EmbeddingBatchResult(
            Transform?.Invoke(vectors) ?? vectors,
            ReportedInputTokens,
            $"fake-request-{Calls.Count}");
    }
}

internal sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("EKH_TEST_SQLSERVER") != "1")
        {
            Skip = "Requires a real SQL Server 2025/Azure SQL vector-capable test instance.";
        }
    }
}
