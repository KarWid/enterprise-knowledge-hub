using EnterpriseKnowledgeHub.IntegrationTests.Documents;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Chunking;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class EmbeddingEnqueueTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChunkPublicationAndEmbeddingEnqueue_CommitOrRollBackTogether(bool failAfterEnqueue)
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await using var db = fixture.Database.CreateContext();
        await DocumentChunkingTests.SeedExtractionAsync(db);
        await fixture.Database.ChunkingScheduler(db).ScheduleAsync(default);

        var work = await fixture.Database.ChunkingQueue(db).ClaimAsync(default);
        var embeddingScheduler = fixture.Scheduler(db);
        var scheduler = failAfterEnqueue ? new ThrowAfterEnqueue(embeddingScheduler) : embeddingScheduler;

        var queue = new DocumentChunkingQueue(
            db,
            fixture.Database.Clock,
            Options.Create(fixture.Database.ChunkingOptions),
            Options.Create(fixture.Database.ChunkingWorkerOptions),
            scheduler);

        DocumentChunkContent[] chunks = [new DocumentChunkContent(0, "Chunk 0", null, 3)];

        // Act and assert the publication outcome
        if (failAfterEnqueue)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => queue.CompleteAsync(work!, chunks, default));
        }
        else
        {
            var completedCount = await queue.CompleteAsync(work!, chunks, default);
            Assert.Equal(1, completedCount);
        }

        // Assert that chunks and the embedding job were committed or rolled back together.
        var set = await db.DocumentChunkingJobs.AsNoTracking().SingleAsync();
        Assert.Equal(failAfterEnqueue ? DocumentChunkingStatus.Processing : DocumentChunkingStatus.Completed, set.Status);
        Assert.Equal(failAfterEnqueue ? 0 : 1, await db.DocumentChunks.CountAsync());
        Assert.Equal(failAfterEnqueue ? 0 : 1, await db.DocumentEmbeddingJobs.CountAsync());
    }

    [Fact]
    public async Task ReplayingABatch_DoesNotDuplicateEmbeddingResults()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var chunkSet = await fixture.SeedAsync(2);

        await using var db = fixture.Database.CreateContext();
        var store = fixture.Store(db);
        var job = await store.ClaimAsync(default);

        var chunks = await store.ReadChunksAsync(job!, afterOrdinal: -1, missingOnly: true, limit: 32, default);

        var inputs = chunks
            .Select(chunk => fixture.Builder.Build(chunk.Id, chunkSet.DocumentTitle, chunk.HeadingPath, chunk.Content, 8191))
            .ToArray();
            
        var batch = await fixture.Provider.GenerateAsync(inputs.Select(input => input.Text).ToArray(), default);

        // Act
        await store.SaveBatchAsync(job!, inputs, batch.Vectors, default);
        await store.SaveBatchAsync(job!, inputs, batch.Vectors, default);

        // Assert
        Assert.Equal(2, await db.DocumentChunkEmbeddings.CountAsync());
    }

    private sealed class ThrowAfterEnqueue(IEmbeddingJobScheduler inner) : IEmbeddingJobScheduler
    {
        public async Task ScheduleCompletedAsync(Guid chunkSetId, CancellationToken ct)
        {
            await inner.ScheduleCompletedAsync(chunkSetId, ct);
            throw new InvalidOperationException("Simulated failure before the publication transaction commits.");
        }

        public Task DiscoverAsync(CancellationToken ct) => inner.DiscoverAsync(ct);
    }
}
