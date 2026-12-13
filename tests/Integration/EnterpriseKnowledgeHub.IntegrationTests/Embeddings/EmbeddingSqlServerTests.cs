using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Domain;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class EmbeddingSqlServerTests
{
    [SqlServerFact]
    public async Task CompetingWorkers_WithReadCommittedSnapshot_OnlyOneOwnsTheJob()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);
        await using (var config = fixture.Database.CreateContext())
        {
            // Exercise claiming against the same snapshot read behavior used by Azure SQL.
            await config.Database.ExecuteSqlRawAsync(
                "ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE");
        }

        // Act
        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = fixture.Database.CreateContext();
            return await fixture.Store(db).ClaimAsync(default);
        }));

        // Assert that a single worker claimed the job.
        var owner = Assert.Single(claims, x => x is not null);
        Assert.NotNull(owner);
        Assert.NotNull(owner.LeaseOwner);

        // Act again after the original lease expires.
        fixture.Database.Clock.Advance(121);
        await using var recoveredDb = fixture.Database.CreateContext();
        var recovered = await fixture.Store(recoveredDb).ClaimAsync(default);

        // Assert that the recovered job has a new owner.
        Assert.NotNull(recovered);
        Assert.NotEqual(owner.LeaseOwner, recovered.LeaseOwner);
        Assert.False(await fixture.Store(recoveredDb).RenewAsync(owner, default));
    }

    [SqlServerFact]
    public async Task ConcurrentEnqueueing_DeduplicatesBothProfileAndLogicalJob()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync(1);
        fixture.Options.ModelVersion = "new-version";

        // Act
        await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = fixture.Database.CreateContext();
            await fixture.Scheduler(db).ScheduleCompletedAsync(set.Id, default);
        }));

        // Assert
        await using var check = fixture.Database.CreateContext();
        Assert.Equal(2, await check.EmbeddingProfiles.CountAsync());
        Assert.Equal(2, await check.DocumentEmbeddingJobs.CountAsync());
        
        var newProfileId = EmbeddingProfile.Create(fixture.Options).Id;
        var newProfileJobs = await check.DocumentEmbeddingJobs
            .Where(job => job.EmbeddingProfileId == newProfileId)
            .ToListAsync();

        Assert.Single(newProfileJobs);
    }

    [SqlServerFact]
    public async Task NativeVector_RoundTripsAndEnforcesDimensionsOwnershipAndUniqueness()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync(1);
        await using var db = fixture.Database.CreateContext();
        var chunk = await db.DocumentChunks.SingleAsync();
        var profile = await db.EmbeddingProfiles.SingleAsync();

        DocumentChunkEmbedding Result(Guid organizationId, float[] values) => new()
        {
            OrganizationId = organizationId,
            DocumentId = set.DocumentId,
            ChunkSetId = set.Id,
            DocumentChunkId = chunk.Id,
            EmbeddingProfileId = profile.Id,
            InputHash = new string('A', 64),
            Vector = new SqlVector<float>(values),
            CreatedAtUtc = DateTime.UtcNow
        };

        // Keep the chunk and its owner valid so the first insert fails on vector length alone.
        db.DocumentChunkEmbeddings.Add(Result(set.OrganizationId, new float[10]));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        // EF still tracks the failed insert as pending. Clear it so each write is tested independently.
        db.ChangeTracker.Clear();

        // Use the correct vector length with a different organization ID to exercise the chunk ownership foreign key.
        db.DocumentChunkEmbeddings.Add(Result(Guid.NewGuid(), new float[1536]));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        // Save a known nonzero value so the read can verify that a coordinate survives the round trip.
        var valid = Result(set.OrganizationId, Enumerable.Repeat(0.25f, 1536).ToArray());
        db.DocumentChunkEmbeddings.Add(valid);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Read the stored vector back from SQL Server.
        var vector = await db.DocumentChunkEmbeddings.Select(x => x.Vector).SingleAsync();
        Assert.Equal(1536, vector.Length);
        Assert.Equal(0.25f, vector.Memory.Span[15]);

        // Check SQL Server's catalog to verify that the migration created a native vector(1536) column.
        var dimensions = await db.Database.SqlQueryRaw<int>(
            """
            SELECT vector_dimensions AS [Value]
            FROM sys.columns
            WHERE object_id = OBJECT_ID(N'knowledge.DocumentChunkEmbeddings') AND name = N'Vector'
            """).SingleAsync();
        Assert.Equal(1536, dimensions);

        // A fresh row ID and different vector still collide on the unique organization, chunk, and profile key.
        db.DocumentChunkEmbeddings.Add(Result(set.OrganizationId, new float[1536]));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [SqlServerFact]
    public async Task DeploymentRateBudget_IsSharedAcrossConcurrentWorkers()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        fixture.Options.RequestsPerMinute = 1;

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var db = fixture.Database.CreateContext();
            return await fixture.Store(db).ReserveRateAsync(10, default);
        }));

        // Assert
        Assert.Single(results, x => !x.HasValue);
    }

    [SqlServerFact]
    public async Task DeploymentRateBudget_LeavesTheCallersDocumentChangesPending()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await using var db = fixture.Database.CreateContext();
        var document = Document.CreatePendingUpload(Guid.NewGuid(), "handbook.md", Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5));
        db.Documents.Add(document);

        // Act
        var retryAt = await fixture.Store(db).ReserveRateAsync(10, CancellationToken.None);

        // Assert
        Assert.False(retryAt.HasValue, $"The embedding rate reservation should succeed immediately. Retry time: {retryAt:O}.");
        
        await using var reader = fixture.Database.CreateContext();
        Assert.False(await reader.Documents.AnyAsync(item => item.Id == document.Id),
            "Reserving the embedding rate budget must not save the pending document.");
        
        await db.SaveChangesAsync();
        Assert.True(await reader.Documents.AnyAsync(item => item.Id == document.Id),
            "The pending document must remain tracked and be saved when the caller calls SaveChangesAsync.");
    }
}
