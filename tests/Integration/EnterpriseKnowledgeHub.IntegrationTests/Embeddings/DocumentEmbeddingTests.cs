using EnterpriseKnowledgeHub.Infrastructure.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit.Sdk;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class DocumentEmbeddingTests
{
    [Theory]
    [InlineData("embedding_metadata_access_denied", 403, false, LogLevel.Error)]
    [InlineData("embedding_metadata_rate_limited", 429, true, LogLevel.Warning)]
    public async Task UnreadyDeployment_LogsFailureAndLeavesJobUnclaimedUntilValidationSucceeds(
        string errorCode, 
        int status, 
        bool transient, 
        LogLevel expectedLevel)
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);
        fixture.Provider.DeploymentFailure = new EmbeddingDeploymentException(errorCode, transient)
        {
            HttpStatusCode = status,
            DiagnosticDetail = "Could not read Azure deployment metadata."
        };

        using var services = fixture.Services();
        // Capture the worker's diagnostics so both permanent and transient errors can be checked.
        var logger = new ReadinessLogger();
        using var worker = new DocumentEmbeddingWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(fixture.WorkerOptions),
            Options.Create(fixture.Options),
            logger);

        // Act
        await worker.RunUntilIdleAsync(default);

        // Assert that the readiness failure leaves the job unclaimed.
        AssertWithMessage("A readiness failure should produce one log entry.", () => Assert.Single(logger.Entries));
        var log = logger.Entries[0];
        AssertWithMessage("The log level should reflect whether the readiness failure is transient.",
            () => Assert.Equal(expectedLevel, log.Level));
        AssertWithMessage("The readiness log should identify the error code.",
            () => Assert.Contains(errorCode, log.Message));
        AssertWithMessage("The readiness log should include the ARM response status.",
            () => Assert.Contains($"ARM HTTP status {status}", log.Message));
        AssertWithMessage("The readiness log should identify the affected deployment.",
            () => Assert.Contains(fixture.Options.DeploymentName, log.Message));
        AssertWithMessage("The readiness log should include the provider diagnostic detail.",
            () => Assert.Contains("Could not read Azure deployment metadata.", log.Message));

        await using var db = fixture.Database.CreateContext();
        var pending = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        // Readiness is checked before claiming, so jobs keep their retry budget during an outage.
        AssertWithMessage("A readiness failure should leave the job pending.",
            () => Assert.Equal(DocumentEmbeddingStatus.Pending, pending.Status));
        AssertWithMessage("A readiness failure should leave the job's attempt count at zero.",
            () => Assert.Equal(0, pending.Attempts));
        AssertWithMessage("A job should remain unclaimed while the deployment is unavailable.",
            () => Assert.Null(pending.LeaseOwner));
        AssertWithMessage("A deployment readiness failure should leave the job's error field empty.",
            () => Assert.Null(pending.LastError));
        AssertWithMessage("An unready deployment should receive no embedding requests.",
            () => Assert.Empty(fixture.Provider.Calls));

        // Act again after the deployment becomes available.
        fixture.Provider.DeploymentFailure = null;
        await worker.RunUntilIdleAsync(default);

        // Assert that the same job is processed.
        var completed = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        AssertWithMessage("Recovery should process the original job.",
            () => Assert.Equal(pending.Id, completed.Id));
        AssertWithMessage("The original job should complete when the deployment is ready.",
            () => Assert.Equal(DocumentEmbeddingStatus.Completed, completed.Status));
        AssertWithMessage("One chunk should need a single provider request after recovery.",
            () => Assert.Single(fixture.Provider.Calls));
        await AssertWithMessageAsync("Recovery should persist the vector for the queued chunk.",
            async () => Assert.Single(await db.DocumentChunkEmbeddings.ToListAsync()));
    }

    [Fact]
    public async Task LeaseRenewsWhileProviderCallIsRunning()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        fixture.WorkerOptions.LeaseSeconds = 30;
        fixture.WorkerOptions.RenewalSeconds = 1;
        
        await fixture.SeedAsync(1);
        fixture.Provider.BeforeResponse = async (_, ct) =>
        {
            // Advance the fake lease clock while keeping the provider request open.
            fixture.Database.Clock.Advance(25);
            // The renewal loop uses a real delay. Give it time to run before passing the original 30-second expiry.
            await Task.Delay(TimeSpan.FromMilliseconds(2200), ct);
            fixture.Database.Clock.Advance(6);
        };

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync("Renewal should let the job finish after its original lease expires.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.SingleAsync()).Status));
        await AssertWithMessageAsync("The worker should save the vector using its renewed lease.",
            async () => Assert.Single(await db.DocumentChunkEmbeddings.ToListAsync()));
    }

    [Fact]
    public async Task AggregateTokenLimit_SplitsBatchesWithoutDroppingInputs()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        // Ten chunks fit within the item limit. A small token budget forces multiple requests.
        fixture.Options.MaxInputTokens = 32;
        fixture.Options.MaxRequestTokens = 32;
        await fixture.SeedAsync(10);
        var tokenizer = new EmbeddingTokenizer(Options.Create(fixture.Options));

        // Act
        await fixture.RunAsync();

        // Assert
        Assert.True(fixture.Provider.Calls.Count > 1, "The aggregate token limit should split the ten chunks into multiple provider requests.");
        AssertWithMessage("Every chunk should be submitted across the split batches.",
            () => Assert.Equal(10, fixture.Provider.Calls.Sum(x => x.Count)));

        Assert.All(fixture.Provider.Calls, inputs =>
        {
            var tokens = inputs.Sum(tokenizer.CountTokens);
            Assert.True(tokens <= fixture.Options.MaxRequestTokens,
                $"Expected a request of at most {fixture.Options.MaxRequestTokens} tokens. Actual: {tokens}.");
        });
    }

    [Fact]
    public async Task PhysicalDeletionDuringCall_PreservesUsageWithoutPublishingVectors()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync(1);
        fixture.Provider.BeforeResponse = async (_, _) =>
        {
            // Remove dependents before deleting the document, while Azure's response is still pending.
            await using var changed = fixture.Database.CreateContext();
            await using var tx = await changed.Database.BeginTransactionAsync();
            await changed.DocumentChunks.Where(x => x.ChunkingId == set.Id).ExecuteDeleteAsync();
            await changed.DocumentChunkingJobs.Where(x => x.Id == set.Id).ExecuteDeleteAsync();
            await changed.DocumentTextExtractions.Where(x => x.DocumentId == set.DocumentId).ExecuteDeleteAsync();
            await changed.Documents.Where(x => x.Id == set.DocumentId).ExecuteDeleteAsync();
            await tx.CommitAsync();
        };

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync("The document deleted during the provider call should stay deleted.",
            async () => Assert.Empty(await db.Documents.ToListAsync()));
        await AssertWithMessageAsync("Deleting the chunk set should remove its embedding job.",
            async () => Assert.Empty(await db.DocumentEmbeddingJobs.ToListAsync()));
        await AssertWithMessageAsync("A deleted document should have no persisted vectors.",
            async () => Assert.Empty(await db.DocumentChunkEmbeddings.ToListAsync()));

        // The provider already processed the request, so usage keeps the original job's IDs.
        var usage = await db.DocumentEmbeddingUsage.SingleAsync();
        AssertWithMessage("Reported usage should retain the deleted document's organization.",
            () => Assert.Equal(set.OrganizationId, usage.OrganizationId));
        AssertWithMessage("Reported usage should retain the deleted document's ID.",
            () => Assert.Equal(set.DocumentId, usage.DocumentId));
        AssertWithMessage("Reported usage should retain the provider's input token count.",
            () => Assert.Equal(37L, usage.InputTokens));
    }

    [Fact]
    public async Task TwoHundredChunks_OneJobSevenCalls_MapsVectorsByIndex()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync();
        await using var db = fixture.Database.CreateContext();

        // Act
        var scheduler = fixture.Scheduler(db);
        // Seeding already scheduled the job. Simulate a repeated notification and a discovery pass.
        await scheduler.ScheduleCompletedAsync(set.Id, CancellationToken.None);
        await scheduler.DiscoverAsync(CancellationToken.None);
        await fixture.RunAsync();

        // Assert
        var job = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        AssertWithMessage("The single job for the chunk set should complete.",
            () => Assert.Equal(DocumentEmbeddingStatus.Completed, job.Status));
        AssertWithMessage("The worker should validate the deployment once for this processing pass.",
            () => Assert.Equal(1, fixture.Provider.DeploymentValidationCount));

        // The default batch size gives six full batches of 32 and a final batch of eight.
        AssertWithMessage("Two hundred chunks should require seven provider requests.",
            () => Assert.Equal(7, fixture.Provider.Calls.Count));
        AssertWithMessage("All 200 chunks should be sent to the provider.",
            () => Assert.Equal(200, fixture.Provider.Calls.Sum(x => x.Count)));

        // Each provider response contributes one usage row for the whole batch.
        var usage = await db.DocumentEmbeddingUsage.AsNoTracking().ToListAsync();
        AssertWithMessage("Each provider response should contribute exactly one usage entry.", () => Assert.Equal(7, usage.Count));
        
        Assert.All(usage, batch =>
        {
            AssertWithMessage("Batch usage should belong to the chunk set's organization.",
                () => Assert.Equal(set.OrganizationId, batch.OrganizationId));
            AssertWithMessage("Batch usage should identify the source document.",
                () => Assert.Equal(set.DocumentId, batch.DocumentId));
            AssertWithMessage("Batch usage should identify the embedding profile.",
                () => Assert.Equal(EmbeddingProfile.Create(fixture.Options).Id, batch.EmbeddingProfileId));
            AssertWithMessage("Batch usage should use the provider's token count.",
                () => Assert.Equal(37L, batch.InputTokens));
            AssertWithMessage("Batch usage should record the fixture's current UTC time.",
                () => Assert.Equal(fixture.Database.Clock.GetUtcNow().UtcDateTime, batch.RecordedAtUtc));
        });

        var results = await db.DocumentChunkEmbeddings.AsNoTracking().ToListAsync();
        AssertWithMessage("Each of the 200 chunks should have one persisted vector.", () => Assert.Equal(200, results.Count));
        var chunks = await db.DocumentChunks.AsNoTracking().ToDictionaryAsync(x => x.Id);

        // The fake puts the chunk ordinal plus one in the first coordinate and returns vectors in reverse order.
        // Matching that value checks that the worker pairs each response index with the right chunk.
        foreach (var result in results)
        {
            AssertWithMessage("Every vector should belong to the source organization.",
                () => Assert.Equal(set.OrganizationId, result.OrganizationId));
            AssertWithMessage("The first vector coordinate should identify the chunk matched by the response index.",
                () => Assert.Equal(chunks[result.DocumentChunkId].Ordinal + 1, result.Vector.Memory.Span[0]));
            AssertWithMessage("Every persisted vector should use the profile's 1,536 dimensions.",
                () => Assert.Equal(1536, result.Vector.Length));
        }
    }

    [Fact]
    public async Task PartialSuccess_ResumesMissingResults()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(65);
        fixture.Provider.FailOnCall = 2;

        // Act and verify the checkpoint after the second batch fails.
        await fixture.RunAsync();
        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync("The first successful batch should leave 32 persisted checkpoints.",
            async () => Assert.Equal(32, await db.DocumentChunkEmbeddings.CountAsync()));
        await AssertWithMessageAsync("A transient batch failure should leave the job eligible for retry.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Pending, (await db.DocumentEmbeddingJobs.SingleAsync()).Status));

        // Act again once the retry is eligible.
        fixture.Database.Clock.Advance(900);
        await fixture.RunAsync();

        // Assert
        // The failed batch is sent again, followed by the last chunk.
        AssertWithMessage("The retry should resend the failed batch followed by the last chunk.",
            () => Assert.Equal([32, 32, 32, 1], fixture.Provider.Calls.Select(inputs => inputs.Count)));
        await AssertWithMessageAsync("Resuming the job should finish embedding all 65 chunks.",
            async () => Assert.Equal(65, await db.DocumentChunkEmbeddings.CountAsync()));
        await AssertWithMessageAsync("The job should complete once all missing embeddings are saved.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync()).Status));

        // In this fixture, the second call throws before returning usage. The three successful responses count once each.
        var requests = await db.DocumentEmbeddingUsage
            .OrderBy(item => item.ProviderRequestId)
            .Select(item => item.ProviderRequestId)
            .ToListAsync();

        AssertWithMessage("Only the three calls that returned usage should have usage entries.",
            () => Assert.Equal(["fake-request-1", "fake-request-3", "fake-request-4"], requests));
    }

    [Theory]
    [InlineData("dimensions")]
    [InlineData("nan")]
    [InlineData("infinity")]
    [InlineData("indexes")]
    [InlineData("count")]
    public async Task InvalidResponse_FailsPermanentlyWithoutPublishingVectors(string invalid)
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(2);
        // Corrupt one part of an otherwise valid response so each case isolates a validation failure.
        fixture.Provider.Transform = vectors =>
        {
            var items = vectors.ToArray();
            switch (invalid)
            {
                case "dimensions":
                    items[0] = items[0] with { Vector = new float[5] };
                    break;
                case "nan":
                case "infinity":
                    var values = items[0].Vector.ToArray();
                    values[0] = invalid == "nan" ? float.NaN : float.PositiveInfinity;
                    items[0] = items[0] with { Vector = values };
                    break;
                case "indexes":
                    items[0] = items[0] with { Index = items[1].Index };
                    break;
                case "count":
                    return items[..1];
            }

            return items;
        };

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync($"The '{invalid}' response should fail the job permanently.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Failed, (await db.DocumentEmbeddingJobs.SingleAsync()).Status));
        await AssertWithMessageAsync($"The '{invalid}' response should leave the chunk set without published vectors.",
            async () => Assert.Empty(await db.DocumentChunkEmbeddings.ToListAsync()));

        // An invalid vector still came from a request that used tokens.
        await AssertWithMessageAsync("Provider-reported usage should be retained for an invalid response.",
            async () => Assert.Equal(37L, (await db.DocumentEmbeddingUsage.SingleAsync()).InputTokens));
    }

    [Fact]
    public async Task DeploymentRateLimit_DefersWithoutFailureAttempts_AndResumesRemainingChunks()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        // One chunk per request makes the second chunk hit the one-request-per-minute limit.
        fixture.Options.BatchSize = 1;
        fixture.Options.RequestsPerMinute = 1;
        await fixture.SeedAsync(2);

        // Act
        await fixture.RunAsync();

        // Assert that the second chunk was deferred.
        await using var db = fixture.Database.CreateContext();
        var job = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();

        AssertWithMessage("Rate limiting should return the job to pending.", () => Assert.Equal(DocumentEmbeddingStatus.Pending, job.Status));
        AssertWithMessage("The deferred job should record the reason it is waiting.", () => Assert.Equal("deployment_rate_limit", job.LastError));

        // Waiting for deployment capacity preserves the job's failure retry budget.
        AssertWithMessage("Rate-limit deferral should preserve the retry budget.", () => Assert.Equal(0, job.Attempts));
        AssertWithMessage("The first rate window should allow one provider request.", () => Assert.Single(fixture.Provider.Calls));
        await AssertWithMessageAsync("The first chunk should be persisted before the job is deferred.", async () => Assert.Equal(1, await db.DocumentChunkEmbeddings.CountAsync()));

        // Act again in a fresh rate window.
        fixture.Database.Clock.Advance(120);
        await fixture.RunAsync();

        // Assert
        AssertWithMessage("The next rate window should submit only the remaining chunk.", () => Assert.Equal(2, fixture.Provider.Calls.Count));
        
        await AssertWithMessageAsync("Both chunks should have vectors after the rate window resets.",
            async () => Assert.Equal(2, await db.DocumentChunkEmbeddings.CountAsync()));
        await AssertWithMessageAsync("The job should complete after the deferred chunk is embedded.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Completed, (await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync()).Status));
    }

    [Fact]
    public async Task SourceReplacedDuringCall_DoesNotPublishVectors()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync(2);
        fixture.Provider.BeforeResponse = async (_, _) =>
        {
            await using var changed = fixture.Database.CreateContext();
            // Changing the ETag invalidates the job's source snapshot while the provider is responding.
            await changed.Documents
                .Where(document => document.Id == set.DocumentId)
                .ExecuteUpdateAsync(update => update.SetProperty(document => document.ValidatedETag, "replaced-source"));
        };

        // Act
        await fixture.RunAsync();

        // Assert
        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync("The response for the superseded source should leave no published vectors.",
            async () => Assert.Empty(await db.DocumentChunkEmbeddings.ToListAsync()));
        await AssertWithMessageAsync("Changing the source ETag should cancel the old job.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Cancelled, (await db.DocumentEmbeddingJobs.SingleAsync()).Status));
    }

    [Fact]
    public async Task LeaseLostDuringCall_PreventsPublishingOrCallingAgain()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        // Seed enough chunks for a second batch so the test can detect work continuing after lease loss.
        await fixture.SeedAsync(40);
        fixture.Provider.BeforeResponse = async (_, _) =>
        {
            // Change the persisted owner from a separate context while the first request is in flight.
            await using var changed = fixture.Database.CreateContext();
            await changed.DocumentEmbeddingJobs.ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseOwner, Guid.NewGuid()));
        };

        // Act
        await fixture.RunAsync();

        // Assert
        AssertWithMessage("A worker that loses the lease should stop before making a second request.",
            () => Assert.Single(fixture.Provider.Calls));

        await using var db = fixture.Database.CreateContext();
        await AssertWithMessageAsync("A worker that loses the lease should leave no published vectors.",
            async () => Assert.Empty(await db.DocumentChunkEmbeddings.ToListAsync()));
    }

    [Fact]
    public async Task ExpiredLease_IsRecovered_StaleOwnerCannotRenewOrComplete()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);

        // Each worker reads the lease from its own context.
        await using var firstContext = fixture.Database.CreateContext();
        await using var secondContext = fixture.Database.CreateContext();
        
        var firstWorker = fixture.Store(firstContext);
        var secondWorker = fixture.Store(secondContext);
        
        var first = await firstWorker.ClaimAsync(default);
        Assert.True(first is not null, "The first worker should claim the job.");
        await AssertWithMessageAsync("The second worker should leave the job with its unexpired owner.",
            async () => Assert.Null(await secondWorker.ClaimAsync(default)));

        // Act after the original lease expires.
        fixture.Database.Clock.Advance(121);
        var second = await secondWorker.ClaimAsync(default);

        // Assert
        Assert.True(second is not null, "The second worker should reclaim the job after the lease expires.");
        AssertWithMessage("The reclaimed job should have a new lease owner.",
            () => Assert.NotEqual(first.LeaseOwner, second.LeaseOwner));
        
        Assert.False(await firstWorker.RenewAsync(first, default),
            "The original worker should be unable to renew the recovered lease.");
        
        await AssertWithMessageAsync("The original worker should be unable to complete the recovered job.",
            () => Assert.ThrowsAsync<EmbeddingLeaseLostException>(() => firstWorker.CompleteAsync(first, default)));
    }

    [Fact]
    public async Task Retention_RemovesOnlySuccessfulJobs_PreservesResultsAndDeduplication()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var set = await fixture.SeedAsync(1);
        await fixture.RunAsync();

        // Move past the default 30-day retention window for completed jobs.
        fixture.Database.Clock.Advance(31 * 86400);
        await using var db = fixture.Database.CreateContext();

        // Act
        await fixture.Store(db).CleanupAsync(CancellationToken.None);

        // Exercise both scheduling paths after the completed job row is gone.
        await fixture.Scheduler(db).ScheduleCompletedAsync(set.Id, CancellationToken.None);
        await fixture.Scheduler(db).DiscoverAsync(CancellationToken.None);

        // Assert
        await AssertWithMessageAsync("Cleanup should remove the completed job without rescheduling it.",
            async () => Assert.Empty(await db.DocumentEmbeddingJobs.ToListAsync()));
        
        await AssertWithMessageAsync("Job cleanup should preserve the embedding.",
            async () => Assert.Single(await db.DocumentChunkEmbeddings.ToListAsync()));
        
        await AssertWithMessageAsync("Job cleanup should preserve the published chunk set.",
            async () => Assert.Single(await db.DocumentChunkingJobs.ToListAsync()));
        
        // The completion receipt tells the scheduler that this chunk set and profile were already processed.
        await AssertWithMessageAsync("The completion receipt should survive cleanup to prevent duplicate scheduling.",
            async () => Assert.Single(await db.DocumentEmbeddingCompletions.ToListAsync()));
        
        await AssertWithMessageAsync("Job cleanup should preserve recorded token usage.",
            async () => Assert.Single(await db.DocumentEmbeddingUsage.ToListAsync()));
        
        AssertWithMessage("Cleanup and rediscovery should leave the original provider call count at one.",
            () => Assert.Single(fixture.Provider.Calls));
    }

    [Fact]
    public async Task PermanentFailure_DoesNotRetry_TransientFailureRespectsRetryAfter()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);
        fixture.Provider.FailOnCall = 1;
        fixture.Provider.RetryAfter = TimeSpan.FromMinutes(20);

        // Act and verify that the transient failure honors Retry-After.
        await fixture.RunAsync();
        await using var db = fixture.Database.CreateContext();
        var pending = await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync();
        
        Assert.True(pending.NextAttemptAt >= fixture.Database.Clock.GetUtcNow().UtcDateTime.AddMinutes(20),
            "The next attempt should honor the provider's 20-minute Retry-After.");

        // Act again with a permanent provider error.
        fixture.Database.Clock.Advance(1201);
        fixture.Provider.FailOnCall = 2;
        fixture.Provider.Transient = false;

        await fixture.RunAsync();

        // Advance beyond the retry window and check that the permanent failure produces no third call.
        fixture.Database.Clock.Advance(5000);
        await fixture.RunAsync();

        // Assert
        AssertWithMessage("The transient failure should retry once, then the permanent failure should stop processing.",
            () => Assert.Equal(2, fixture.Provider.Calls.Count));
        
        await AssertWithMessageAsync("The permanent provider error should leave the job failed.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Failed, (await db.DocumentEmbeddingJobs.AsNoTracking().SingleAsync()).Status));
    }

    [Fact]
    public async Task EmbeddingStage_ConsumesPersistedChunksForAnyFormat_AndIsolatesOrganizationAndVersion()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        var old = await fixture.SeedAsync(1);
        // The fixture seeds persisted chunks for a PDF in a separate organization without running a PDF extractor.
        var pdf = await fixture.SeedAsync(2, name: "guide.pdf");
        await using var db = fixture.Database.CreateContext();
        fixture.Database.Clock.Advance(1);
        
        // A newer chunking job makes the older set ineligible as soon as the newer job exists.
        var newer = new DocumentChunkingJob
        {
            OrganizationId = old.OrganizationId,
            DocumentId = old.DocumentId,
            ExtractionId = old.ExtractionId,
            SourceETag = old.SourceETag,
            FormatId = "markdown",
            ConfigurationKey = "new-version",
            CreatedAt = fixture.Database.Clock.GetUtcNow().UtcDateTime
        };
        db.DocumentChunkingJobs.Add(newer);
        await db.SaveChangesAsync();

        // Act
        await fixture.RunAsync();

        // Assert
        AssertWithMessage("Only the eligible PDF chunk set should make a provider request.",
            () => Assert.Single(fixture.Provider.Calls));
        
        var embeddings = await db.DocumentChunkEmbeddings.ToListAsync();
        AssertWithMessage("Both persisted PDF chunks should get embeddings.", () => Assert.Equal(2, embeddings.Count));
        Assert.All(embeddings, embedding =>
        {
            AssertWithMessage("The PDF embeddings should belong to the PDF's organization.",
                () => Assert.Equal(pdf.OrganizationId, embedding.OrganizationId));
            AssertWithMessage("The PDF embeddings should belong to the eligible PDF chunk set.",
                () => Assert.Equal(pdf.Id, embedding.ChunkSetId));
        });
        await AssertWithMessageAsync("The superseded chunk set should have its embedding job cancelled.",
            async () => Assert.Equal(DocumentEmbeddingStatus.Cancelled, (await db.DocumentEmbeddingJobs.SingleAsync(x => x.ChunkSetId == old.Id)).Status));
    }

    [Fact]
    public async Task StaleHash_IsNotAcceptedAsACompletedCheckpoint()
    {
        // Arrange
        using var fixture = new EmbeddingTestDatabase();
        await fixture.SeedAsync(1);
        await fixture.RunAsync();
        await using var db = fixture.Database.CreateContext();

        // Keep the vector but corrupt its hash, then remove the scheduling metadata so discovery revisits the chunk set.
        await db.DocumentChunkEmbeddings.ExecuteUpdateAsync(s => s.SetProperty(x => x.InputHash, new string('0', 64)));
        await db.DocumentEmbeddingCompletions.ExecuteDeleteAsync();
        await db.DocumentEmbeddingJobs.ExecuteDeleteAsync();

        // Act
        await fixture.RunAsync();

        // Assert
        // The only provider call was the original one. Checkpoint verification detects the mismatch.
        AssertWithMessage("Checkpoint verification should detect the mismatch without another provider call.",
            () => Assert.Single(fixture.Provider.Calls));
        var job = await db.DocumentEmbeddingJobs.SingleAsync();
        AssertWithMessage("A job with a stale checkpoint should fail.",
            () => Assert.Equal(DocumentEmbeddingStatus.Failed, job.Status));
        AssertWithMessage("The failure should explain that the embedding profile needs a rebuild.",
            () => Assert.Equal("stale_input_hash_rebuild_profile", job.LastError));
    }

    // xUnit's typed assertions provide the expected and actual values. Add the test's intent to that failure.
    private static void AssertWithMessage(string message, Action assertion)
    {
        try
        {
            assertion();
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{message}{Environment.NewLine}{exception.Message}", exception);
        }
    }

    private static async Task AssertWithMessageAsync(string message, Func<Task> assertion)
    {
        try
        {
            await assertion();
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{message}{Environment.NewLine}{exception.Message}", exception);
        }
    }

    private sealed class ReadinessLogger : ILogger<DocumentEmbeddingWorker>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
