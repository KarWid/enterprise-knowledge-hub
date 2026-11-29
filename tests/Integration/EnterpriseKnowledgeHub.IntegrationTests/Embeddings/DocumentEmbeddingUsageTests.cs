using EnterpriseKnowledgeHub.IntegrationTests.Documents;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain;
using EnterpriseKnowledgeHub.Modules.Organizations.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class DocumentEmbeddingUsageTests
{
    [Fact]
    public async Task UsageWriteFailure_AllowsEmbeddingsToComplete()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);

        // Act
        await fixture.RunAsync(new RejectInsert<DocumentEmbeddingUsage>());

        // Assert
        await using var db = fixture.Database.CreateContext();
        Assert.Empty(await db.DocumentEmbeddingUsage.ToListAsync());
        Assert.Single(await db.DocumentChunkEmbeddings.ToListAsync());
        Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.SingleAsync()).Status);
    }

    [Fact]
    public async Task VectorWriteFailure_PreservesReportedUsage()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);

        // Act
        await fixture.RunAsync(new RejectInsert<DocumentChunkEmbedding>());

        // Assert
        await using var db = fixture.Database.CreateContext();
        Assert.Empty(await db.DocumentChunkEmbeddings.ToListAsync());
        Assert.Equal(DocumentEmbeddingStatus.Pending, (await db.DocumentEmbeddingJobs.SingleAsync()).Status);
        Assert.Equal(37L, (await db.DocumentEmbeddingUsage.SingleAsync()).InputTokens);
    }

    [Fact]
    public async Task MissingUsageRecordsUnknownAndAllowsEmbeddingsToComplete()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        fixture.Provider.ReportedInputTokens = null;
        await fixture.SeedAsync(1);

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        Assert.Null((await db.DocumentEmbeddingUsage.SingleAsync()).InputTokens);
        Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.SingleAsync()).Status);
    }

    [Fact]
    public async Task ReplayingAUsageWriteCountsOnce_AndEachNewRequestCountsSeparately()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);

        await using var db = fixture.Database.CreateContext();
        var store = fixture.Store(db);

        var job = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        var requestId = Guid.NewGuid();
        var newRequestId = Guid.NewGuid();

        // Act
        await store.RecordUsageAsync(job, requestId, 37, "azure-response");
        await store.RecordUsageAsync(job, requestId, 37, "azure-response");
        // A fresh local request ID counts as a separate call even if the provider ID is repeated.
        await store.RecordUsageAsync(job, newRequestId, 19, "azure-response");

        // Assert
        var usage = await db.DocumentEmbeddingUsage.ToDictionaryAsync(item => item.RequestId);
        Assert.Equal(2, usage.Count);
        Assert.Equal(37L, usage[requestId].InputTokens);
        Assert.Equal(19L, usage[newRequestId].InputTokens);
    }

    [Fact]
    public async Task UsageKeepsHistoricalAttributionWhenTheDocumentIsDeleted()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await using var db = fixture.Database.CreateContext();
        var document = await DocumentTextExtractionTests.ReserveAsync(db);
        var usage = new DocumentEmbeddingUsage(37)
        {
            RequestId = Guid.NewGuid(),
            OrganizationId = document.OrganizationId,
            DocumentId = document.Id,
            EmbeddingProfileId = EmbeddingProfile.Create(fixture.Options).Id,
            RecordedAtUtc = fixture.Database.Clock.GetUtcNow().UtcDateTime
        };
        db.DocumentEmbeddingUsage.Add(usage);
        await db.SaveChangesAsync();

        // Act
        var deletedCount = await db.Documents.Where(item => item.Id == document.Id).ExecuteDeleteAsync();

        // Assert
        Assert.Equal(1, deletedCount);
        var retained = await db.DocumentEmbeddingUsage.AsNoTracking().SingleAsync();
        Assert.Equal(usage.RequestId, retained.RequestId);
        Assert.Equal(document.OrganizationId, retained.OrganizationId);
        Assert.Equal(document.Id, retained.DocumentId);
        Assert.Equal(37L, retained.InputTokens);
    }

    [Fact]
    public async Task NegativeUsageIsRejectedWithoutBlockingEmbeddings()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        fixture.Provider.ReportedInputTokens = -1;
        await fixture.SeedAsync(1);

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        Assert.Empty(await db.DocumentEmbeddingUsage.ToListAsync());
        Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.SingleAsync()).Status);
    }

    [Fact]
    public async Task UsageRetentionRemovesExpiredRowsInBoundedBatches()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        fixture.WorkerOptions.UsageRetentionDays = 90;
        fixture.WorkerOptions.MaintenanceBatchSize = 1;

        await fixture.SeedAsync(1);
        await using var db = fixture.Database.CreateContext();
        var store = fixture.Store(db);

        var job = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        
        var oldestRequestId = Guid.NewGuid();
        await store.RecordUsageAsync(job, oldestRequestId, 37, null);
        
        fixture.Database.Clock.Advance(1);
        await store.RecordUsageAsync(job, Guid.NewGuid(), 19, null);
        
        fixture.Database.Clock.Advance(91 * 86400);
        var recentRequestId = Guid.NewGuid();
        await store.RecordUsageAsync(job, recentRequestId, 11, null);

        // Act
        await store.CleanupAsync(default);

        // Assert
        var remaining = await db.DocumentEmbeddingUsage.Select(item => item.RequestId).ToListAsync();
        Assert.Equal(2, remaining.Count);
        Assert.DoesNotContain(oldestRequestId, remaining);
        Assert.Contains(recentRequestId, remaining);

        // Act again to remove the second expired row.
        await store.CleanupAsync(default);

        // Assert that the recent row survives both passes.
        Assert.Equal(recentRequestId, (await db.DocumentEmbeddingUsage.SingleAsync()).RequestId);
    }

    private sealed class RejectInsert<TEntity> : SaveChangesInterceptor where TEntity : class
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<TEntity>().Any(entry => entry.State == EntityState.Added))
            {
                throw new InvalidOperationException("Simulated insert failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
