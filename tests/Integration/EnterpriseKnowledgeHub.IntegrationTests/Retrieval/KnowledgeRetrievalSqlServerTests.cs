using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using EnterpriseKnowledgeHub.IntegrationTests.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Xunit.Sdk;
using static EnterpriseKnowledgeHub.IntegrationTests.AssertionMessages;
using static EnterpriseKnowledgeHub.IntegrationTests.Retrieval.QuestionEmbeddingProvider;

namespace EnterpriseKnowledgeHub.IntegrationTests.Retrieval;

public sealed class KnowledgeRetrievalSqlServerTests
{
    private const string Question = "Where is the handbook?";

    [SqlServerFact]
    public async Task RanksByCosineDistanceWithStableTiesAndBoundedResults()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        const string documentTitle = "handbook.md";
        var chunkSet = await host.Embeddings.SeedAsync(7, organization, documentTitle);
        
        // Choose document vectors that give a predictable ranking against the question vector (1, 0).
        // Chunks 1 and 2 point in the same direction, so the ranking must break their tie by chunk ID.
        ReadOnlyMemory<float>[] vectorsByChunkOrdinal =
            [Vector(0, 1), Vector(1, 0), Vector(2, 0), Vector(1, 1), Vector(-1, 0), Vector(-1, 1), Vector(1, 2)];
        
        // Replace the fake provider's vector for each chunk before the worker saves it to SQL.
        // This fixture sends all seven chunks in one batch in ordinal order. The provider returns
        // the results in reverse order, so use each result's input index to pick its vector.
        host.Embeddings.Provider.Transform = embeddings =>
            embeddings.Select(embedding => embedding with { Vector = vectorsByChunkOrdinal[embedding.Index] }).ToList();

        await using var db = host.Embeddings.Database.CreateContext();
        // Include a passage with no heading so the search is tested with both forms of section metadata.
        const int chunkWithoutSectionOrdinal = 3;

        await db.DocumentChunks
            .Where(chunk => chunk.ChunkingId == chunkSet.Id && chunk.Ordinal == chunkWithoutSectionOrdinal)
            .ExecuteUpdateAsync(update => update.SetProperty(chunk => chunk.HeadingPath, (string?)null));
            
        await host.Embeddings.RunAsync();

        // Build the expected ranking. Read the tied IDs in SQL order to match SQL Server's
        // uniqueidentifier comparison rules.
        var chunksInIdOrder = await db.DocumentChunks
            .Where(chunk => chunk.ChunkingId == chunkSet.Id)
            .OrderBy(chunk => chunk.Id)
            .ToListAsync();

        var tiedChunkIds = chunksInIdOrder.Where(chunk => chunk.Ordinal is 1 or 2).Select(chunk => chunk.Id);
        var chunksByOrdinal = chunksInIdOrder.ToDictionary(chunk => chunk.Ordinal);
        Guid[] expectedDefaultChunkIds =
        [
            ..tiedChunkIds,
            chunksByOrdinal[chunkWithoutSectionOrdinal].Id,
            chunksByOrdinal[6].Id,
            chunksByOrdinal[0].Id
        ];

        // Act
        var defaultPassages = await host.SearchAsync(organization, $"  {Question}\r\n");
        var topPassages = await host.SearchAsync(organization, Question, limit: 1);
        var allPassages = await host.SearchAsync(organization, Question, limit: IKnowledgeRetriever.MaximumLimit);

        // Assert
        // Check the ordering and how much of that ordering each requested limit returns.
        AssertWithMessage("The default search must return five passages ordered by distance and then chunk ID.",
            () => Assert.Equal(expectedDefaultChunkIds, defaultPassages.Select(passage => passage.ChunkId)));
        AssertWithMessage("A limit of one must return only the highest-ranked passage.",
            () => Assert.Equal(defaultPassages.Take(1), topPassages));
        AssertWithMessage("The maximum limit must allow all eligible chunks in the fixture.",
            () => Assert.Equal(chunksInIdOrder.Count, allPassages.Count));
        AssertWithMessage("The default results must match the prefix of the full ranking.",
            () => Assert.Equal(defaultPassages, allPassages.Take(defaultPassages.Count)));

        // Check the scores against the cosine distances between the question and the fixture vectors.
        double[] expectedDistances = [0, 0, 1 - 1 / Math.Sqrt(2), 1 - 1 / Math.Sqrt(5), 1];
        for (var index = 0; index < expectedDistances.Length; index++)
        {
            AssertWithMessage($"The passage at rank {index + 1} must have the expected cosine distance.",
                () => Assert.Equal(expectedDistances[index], defaultPassages[index].Distance, precision: 6));
        }

        // Check the source metadata and exact stored text used when citing a passage.
        AssertWithMessage("Passages must include the stored section path when available.",
            () => Assert.Equal("Handbook", defaultPassages[0].SectionPath));
        AssertWithMessage("A chunk without a section path must return null for that metadata.",
            () => Assert.Null(defaultPassages[2].SectionPath));
        var chunksById = chunksInIdOrder.ToDictionary(chunk => chunk.Id);
        foreach (var passage in defaultPassages)
        {
            AssertWithMessage("The passage must identify its source document.", () => Assert.Equal(chunkSet.DocumentId, passage.DocumentId));
            AssertWithMessage("The passage must include the source document title.", () => Assert.Equal(documentTitle, passage.DocumentTitle));
            AssertWithMessage($"Passage {passage.ChunkId} must return the original chunk text.", () => Assert.Equal(chunksById[passage.ChunkId].Content, passage.Text));
        }

        AssertWithMessage("Each search must send only the trimmed question to the embedding provider.", () => Assert.Equal(new[] { Question, Question, Question }, host.QuestionProvider.Inputs));
        var documentEmbeddingUsageCount = await db.DocumentEmbeddingUsage.CountAsync();
        
        AssertWithMessage(
            "Question embeddings must leave only the document worker's usage record in the database.",
            () => Assert.Equal(1, documentEmbeddingUsageCount));
    }

    [SqlServerFact]
    public async Task EmployeeSearchFiltersOrganizationAndUnavailableContentBeforeTakingTheTopResult()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.Employee);
        var otherOrganization = await host.AddOrganizationAsync("Other", OrganizationRole.OrganizationOwner);

        // Complete embedding for both Organizations before changing which sources are available.
        var eligibleChunkSet = await host.Embeddings.SeedAsync(1, organization, "visible.md");
        await host.Embeddings.SeedAsync(1, otherOrganization, "other-organization.md");

        var archived = await host.Embeddings.SeedAsync(1, organization, "archived.md");
        var stale = await host.Embeddings.SeedAsync(1, organization, "stale-source.md");
        var superseded = await host.Embeddings.SeedAsync(1, organization, "superseded.md");
        await host.Embeddings.RunAsync();

        await using var db = host.Embeddings.Database.CreateContext();
        // Every excluded passage is closer to the question than the eligible passage.
        var eligibleEmbedding = await db.DocumentChunkEmbeddings.SingleAsync(item => item.ChunkSetId == eligibleChunkSet.Id);
        eligibleEmbedding.Vector = new SqlVector<float>(Vector(0, 1));

        // Invalidate existing embeddings by archiving a document, changing its source ETag or scheduling a newer chunk set.
        await db.Documents
            .Where(document => document.Id == archived.DocumentId)
            .ExecuteUpdateAsync(update => update.SetProperty(document => document.Status, DocumentStatus.Archived));
        
        await db.Documents
            .Where(document => document.Id == stale.DocumentId)
            .ExecuteUpdateAsync(update => update.SetProperty(document => document.ValidatedETag, "different-source-etag"));
        
        db.DocumentChunkingJobs.Add(new DocumentChunkingJob
        {
            OrganizationId = organization,
            DocumentId = superseded.DocumentId,
            ExtractionId = superseded.ExtractionId,
            SourceETag = superseded.SourceETag,
            FormatId = superseded.FormatId,
            ConfigurationKey = "new-configuration",
            CreatedAt = superseded.CreatedAt.AddSeconds(1),
            Status = DocumentChunkingStatus.Pending
        });
        
        await db.SaveChangesAsync();

        // Simulate an interrupted embedding job with a saved vector and no completion receipt.
        var incompleteChunkSet = await host.Embeddings.SeedAsync(2, organization, "incomplete.md");
        var store = host.Embeddings.Store(db);

        var embeddingJob = await store.ClaimAsync(CancellationToken.None)
            ?? throw new XunitException("The fixture must have a claimable job for the incomplete chunk set.");

        AssertWithMessage("The claimed job must belong to the incomplete chunk set.", () => Assert.Equal(incompleteChunkSet.Id, embeddingJob.ChunkSetId));
        var firstChunk = await db.DocumentChunks.SingleAsync(chunk => chunk.ChunkingId == incompleteChunkSet.Id && chunk.Ordinal == 0);
        var input = host.Embeddings.Builder.Build(
            firstChunk.Id, 
            incompleteChunkSet.DocumentTitle,
            firstChunk.HeadingPath, 
            firstChunk.Content, 
            host.Embeddings.Options.MaxInputTokens);

        await store.SaveBatchAsync(embeddingJob, [input], [new(0, Vector(1, 0))], CancellationToken.None);

        // Act
        var passages = await host.SearchAsync(organization, Question, limit: 1);

        // Assert
        var passage = AssertWithMessage("The Employee must receive the top eligible passage.", () => Assert.Single(passages));
        AssertWithMessage("Closer unavailable passages must be filtered out before taking the top result.", () => Assert.Equal(eligibleChunkSet.DocumentId, passage.DocumentId));
        AssertWithMessage("The Employee must receive the original text of the eligible passage.", () => Assert.Equal("Chunk 0", passage.Text));
        AssertWithMessage("The eligible orthogonal vector must have cosine distance 1.", () => Assert.Equal(1, passage.Distance, precision: 6));
    }

    [SqlServerFact]
    public async Task ExactProfileMatchingExcludesCompletedEmbeddingsFromAnotherModelVersion()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        var set = await host.Embeddings.SeedAsync(1, organization);
        await host.Embeddings.RunAsync();

        // Switch profiles while only the previous profile's completed vectors exist.
        host.Embeddings.Options.ModelVersion = "another-model-version";

        // Act
        var beforeReembedding = await host.SearchAsync(organization, Question);

        // Give the new profile a different score so the result reveals which version SQL used.
        host.Embeddings.Provider.Transform = vectors => vectors.Select(vector => vector with { Vector = Vector(0, 1) }).ToList();
        await host.Embeddings.RunAsync();

        var afterReembedding = await host.SearchAsync(organization, Question);

        // Assert
        AssertWithMessage("Completed embeddings from the previous model version must be excluded.", () => Assert.Empty(beforeReembedding));
        var passage = AssertWithMessage("The current profile must return the re-embedded chunk exactly once.", () => Assert.Single(afterReembedding));
        AssertWithMessage("Re-embedding must make the same document searchable under the current profile.", () => Assert.Equal(set.DocumentId, passage.DocumentId));
        AssertWithMessage("The distance must come from the current profile's orthogonal vector.", () => Assert.Equal(1, passage.Distance, precision: 6));
    }

    [SqlServerFact]
    public async Task CompletedPassagesStaySearchableAfterJobHistoryCleanup()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        var set = await host.Embeddings.SeedAsync(1, organization);
        await host.Embeddings.RunAsync();
        await using var db = host.Embeddings.Database.CreateContext();

        // Advance the clock past job retention so normal cleanup removes the completed job.
        var retentionPeriod = TimeSpan.FromDays(host.Embeddings.WorkerOptions.CompletedRetentionDays + 1);
        host.Embeddings.Database.Clock.Advance((int)retentionPeriod.TotalSeconds);
        await host.Embeddings.Store(db).CleanupAsync(CancellationToken.None);

        Assert.False(await db.DocumentEmbeddingJobs.AnyAsync(), "Cleanup must remove the completed embedding job before the search.");

        // Act
        var passages = await host.SearchAsync(organization, Question);

        // Assert
        var passage = AssertWithMessage("The completion receipt must keep the passage searchable after job cleanup.", () => Assert.Single(passages));
        AssertWithMessage("The passage must still identify the original document after cleanup.", () => Assert.Equal(set.DocumentId, passage.DocumentId));
        AssertWithMessage("The retained vector must still match the question at distance zero.", () => Assert.Equal(0, passage.Distance, precision: 6));
    }

    [SqlServerFact]
    public async Task DocumentDeletedDuringQuestionEmbeddingCannotBeReturned()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        var set = await host.Embeddings.SeedAsync(1, organization);

        await host.Embeddings.RunAsync();
        // Delete the source while the question is being embedded, just before retrieval queries SQL.
        host.QuestionProvider.BeforeResponse = async () =>
        {
            await using var db = host.Embeddings.Database.CreateContext();
            await db.DocumentChunks.Where(chunk => chunk.ChunkingId == set.Id).ExecuteDeleteAsync();
            await db.DocumentChunkingJobs.Where(chunking => chunking.Id == set.Id).ExecuteDeleteAsync();
            await db.DocumentTextExtractions.Where(extraction => extraction.Id == set.ExtractionId).ExecuteDeleteAsync();
            await db.Documents.Where(document => document.Id == set.DocumentId).ExecuteDeleteAsync();
        };

        // Act
        var passages = await host.SearchAsync(organization, Question);

        // Assert
        AssertWithMessage("A document deleted during embedding must be absent from retrieval results.", () => Assert.Empty(passages));
        AssertWithMessage("The question provider must be called once to trigger the deletion.", () => Assert.Single(host.QuestionProvider.Inputs));
    }
}
