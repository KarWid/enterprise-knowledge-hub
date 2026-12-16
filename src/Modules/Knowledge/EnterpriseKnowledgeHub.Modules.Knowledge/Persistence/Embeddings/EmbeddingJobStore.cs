using System.Data;
using System.Security.Cryptography;
using System.Text;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

internal sealed class EmbeddingJobStore(
    KnowledgeDbContext db,
    IOptions<EmbeddingOptions> options,
    IOptions<DocumentEmbeddingWorkerOptions> worker,
    TimeProvider clock,
    ILogger<EmbeddingJobStore> logger) : IEmbeddingJobStore
{
    /// <summary>
    /// Queries completed, non-empty chunking runs whose source ETag matches
    /// the uploaded document's validated ETag.
    /// </summary>
    /// <remarks>
    /// A run is superseded as soon as a later run exists for the same organization and document,
    /// even if that later run is still pending. The query can be narrowed to a specific chunk set.
    /// </remarks>
    internal static IQueryable<DocumentChunkingJob> CurrentChunkSets(KnowledgeDbContext db) =>
        db.DocumentChunkingJobs.Where(set =>
            set.Status == DocumentChunkingStatus.Completed &&
            set.ChunkCount > 0 &&
            db.Documents.Any(d =>
                d.Id == set.DocumentId &&
                d.OrganizationId == set.OrganizationId &&
                d.Status == DocumentStatus.Uploaded &&
                d.ValidatedETag == set.SourceETag) &&
            !db.DocumentChunkingJobs.Any(newer =>
                newer.OrganizationId == set.OrganizationId &&
                newer.DocumentId == set.DocumentId &&
                newer.CreatedAt > set.CreatedAt));

    // Keep ownership in the query so updates stop matching after the lease expires or changes hands.
    private IQueryable<DocumentEmbeddingJob> Owned(DocumentEmbeddingJob job) =>
        db.DocumentEmbeddingJobs.Where(x =>
            x.Id == job.Id &&
            x.OrganizationId == job.OrganizationId &&
            x.ChunkSetId == job.ChunkSetId &&
            x.EmbeddingProfileId == job.EmbeddingProfileId &&
            x.Status == DocumentEmbeddingStatus.Processing &&
            x.LeaseOwner == job.LeaseOwner &&
            x.LeaseExpiresAt > clock.GetUtcNow().UtcDateTime);

    public async Task<DocumentEmbeddingJob?> ClaimAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            return null;
        }

        var profileId = EmbeddingProfile.Create(options.Value).Id;
        while (true)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var runnable = db.DocumentEmbeddingJobs.Where(x =>
                x.EmbeddingProfileId == profileId &&
                x.Status == DocumentEmbeddingStatus.Pending &&
                x.NextAttemptAt <= now);

            var expired = db.DocumentEmbeddingJobs.Where(x =>
                x.EmbeddingProfileId == profileId &&
                x.Status == DocumentEmbeddingStatus.Processing &&
                x.LeaseExpiresAt <= now);

            // Recover abandoned work before looking for a pending job.
            var candidates = await expired
                .OrderBy(x => x.LeaseExpiresAt)
                .ThenBy(x => x.Id)
                .Select(x => x.Id)
                .Take(worker.Value.Concurrency)
                .ToListAsync(ct);

            if (candidates.Count == 0)
            {
                candidates = await runnable
                    .OrderBy(x => x.NextAttemptAt)
                    .ThenBy(x => x.Id)
                    .Select(x => x.Id)
                    .Take(worker.Value.Concurrency)
                    .ToListAsync(ct);
            }

            if (candidates.Count == 0)
            {
                return null;
            }

            foreach (var id in candidates)
            {
                var owner = Guid.NewGuid();

                // Recheck eligibility in the UPDATE so only one worker can claim a job under READ_COMMITTED_SNAPSHOT.
                var won = await db.DocumentEmbeddingJobs
                    .Where(x =>
                        x.Id == id &&
                        x.EmbeddingProfileId == profileId &&
                        (x.Status == DocumentEmbeddingStatus.Pending && x.NextAttemptAt <= now ||
                         x.Status == DocumentEmbeddingStatus.Processing && x.LeaseExpiresAt <= now))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.Status, DocumentEmbeddingStatus.Processing)
                        .SetProperty(x => x.LeaseOwner, owner)
                        .SetProperty(x => x.LeaseExpiresAt, now.AddSeconds(worker.Value.LeaseSeconds))
                        .SetProperty(x => x.Attempts, x => x.Attempts + 1), ct);

                if (won == 1)
                {
                    return await db.DocumentEmbeddingJobs
                        .AsNoTracking()
                        .SingleAsync(x => x.Id == id && x.LeaseOwner == owner, ct);
                }
            }

            // Check the queue again if other workers claimed every candidate.
        }
    }

    public async Task<bool> RenewAsync(DocumentEmbeddingJob job, CancellationToken ct)
    {
        var leaseExpiresAt = clock.GetUtcNow().UtcDateTime.AddSeconds(worker.Value.LeaseSeconds);

        return await Owned(job).ExecuteUpdateAsync(s => s.SetProperty(x => x.LeaseExpiresAt, leaseExpiresAt), ct) == 1;
    }

    /// <inheritdoc />
    public async Task<EmbeddingSource?> GetSourceAsync(DocumentEmbeddingJob job, CancellationToken ct)
    {
        if (!await Owned(job).AnyAsync(ct))
        {
            throw new EmbeddingLeaseLostException();
        }

        return await CurrentChunkSets(db)
            .Where(x => x.OrganizationId == job.OrganizationId && x.DocumentId == job.DocumentId && x.Id == job.ChunkSetId)
            .Select(x => new EmbeddingSource(x.DocumentTitle, x.ChunkCount!.Value))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<EmbeddingChunkSource>> ReadChunksAsync(
        DocumentEmbeddingJob job,
        int afterOrdinal,
        bool missingOnly,
        int limit,
        CancellationToken ct)
    {
        if (limit is < 1 or > 32)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        var chunks = db.DocumentChunks
            .AsNoTracking()
            .Where(x =>
                x.OrganizationId == job.OrganizationId &&
                x.DocumentId == job.DocumentId &&
                x.ChunkingId == job.ChunkSetId &&
                x.Ordinal > afterOrdinal);

        if (missingOnly)
        {
            chunks = chunks.Where(x => !db.DocumentChunkEmbeddings.Any(e =>
                e.OrganizationId == x.OrganizationId &&
                e.DocumentChunkId == x.Id &&
                e.EmbeddingProfileId == job.EmbeddingProfileId));
        }

        // Completion verification needs the saved input hash. Leave the vector payload in the database.
        return await chunks
            .OrderBy(x => x.Ordinal)
            .Select(x => new EmbeddingChunkSource(
                x.Id,
                x.Ordinal,
                x.Content,
                x.HeadingPath,
                db.DocumentChunkEmbeddings
                    .Where(e =>
                        e.OrganizationId == x.OrganizationId &&
                        e.DocumentChunkId == x.Id &&
                        e.EmbeddingProfileId == job.EmbeddingProfileId)
                    .Select(e => e.InputHash)
                    .FirstOrDefault()))
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task RecordUsageAsync(
        DocumentEmbeddingJob job, 
        Guid requestId, 
        long? inputTokens, 
        string? providerRequestId)
    {
        // Azure has already processed the request. Give the stats write its own deadline so it can finish if the job is cancelled.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        try
        {
            providerRequestId = !string.IsNullOrWhiteSpace(providerRequestId) && providerRequestId.Length <= DocumentEmbeddingUsage.MaximumProviderRequestIdLength
                ? providerRequestId
                : null;

            // Use the ownership captured by the job. The document may have been deleted during the call.
            var record = new DocumentEmbeddingUsage(inputTokens)
            {
                RequestId = requestId,
                OrganizationId = job.OrganizationId,
                DocumentId = job.DocumentId,
                EmbeddingProfileId = job.EmbeddingProfileId,
                ProviderRequestId = providerRequestId,
                RecordedAtUtc = clock.GetUtcNow().UtcDateTime
            };

            await InsertUsageAsync(record, deadline.Token);
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Could not record embedding token statistics for request {RequestId}, document {DocumentId}, organization {OrganizationId}.",
                requestId,
                job.DocumentId,
                job.OrganizationId);
        }
    }

    private async Task InsertUsageAsync(DocumentEmbeddingUsage record, CancellationToken ct)
    {
        db.DocumentEmbeddingUsage.Add(record);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The request ID stays the same when a write is replayed. A fresh provider call has its own ID.
            if (!await db.DocumentEmbeddingUsage.AnyAsync(item =>
                item.RequestId == record.RequestId &&
                item.OrganizationId == record.OrganizationId &&
                item.DocumentId == record.DocumentId &&
                item.EmbeddingProfileId == record.EmbeddingProfileId &&
                item.InputTokens == record.InputTokens, ct))
            {
                throw;
            }
        }
        finally
        {
            db.Entry(record).State = EntityState.Detached;
        }
    }

    public async Task SaveBatchAsync(
        DocumentEmbeddingJob job,
        IReadOnlyList<EmbeddingInput> inputs,
        IReadOnlyList<IndexedEmbedding> vectors,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Renewing the lease locks the job row for this transaction after verifying ownership and the source.
        var renewedLeaseCount = await Owned(job)
            .Where(x => CurrentChunkSets(db).Any(set => set.Id == x.ChunkSetId && set.OrganizationId == x.OrganizationId))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.LeaseExpiresAt, clock.GetUtcNow().UtcDateTime.AddSeconds(worker.Value.LeaseSeconds)), ct);

        if (renewedLeaseCount != 1)
        {
            throw new EmbeddingLeaseLostException();
        }

        var records = new List<DocumentChunkEmbedding>();

        try
        {
            foreach (var vector in vectors)
            {
                var input = inputs[vector.Index];

                var existingHash = await db.DocumentChunkEmbeddings
                    .Where(x =>
                        x.OrganizationId == job.OrganizationId &&
                        x.DocumentChunkId == input.ChunkId &&
                        x.EmbeddingProfileId == job.EmbeddingProfileId)
                    .Select(x => x.InputHash)
                    .SingleOrDefaultAsync(ct);

                if (existingHash is not null)
                {
                    // A prior attempt may already have saved this vector. Reuse it only for the exact same input.
                    if (existingHash != input.Hash)
                    {
                        throw new EmbeddingException("stale_input_hash_rebuild_profile", false);
                    }

                    continue;
                }

                records.Add(new DocumentChunkEmbedding
                {
                    OrganizationId = job.OrganizationId,
                    DocumentId = job.DocumentId,
                    ChunkSetId = job.ChunkSetId,
                    DocumentChunkId = input.ChunkId,
                    EmbeddingProfileId = job.EmbeddingProfileId,
                    InputHash = input.Hash,
                    Vector = new SqlVector<float>(vector.Vector),
                    CreatedAtUtc = clock.GetUtcNow().UtcDateTime
                });
            }

            db.DocumentChunkEmbeddings.AddRange(records);

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            // Clear this batch from the context so a rolled-back insert cannot carry over into a later save.
            foreach (var record in records)
            {
                db.Entry(record).State = EntityState.Detached;
            }
        }
    }

    public async Task CompleteAsync(DocumentEmbeddingJob job, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;

        // The processor checks input hashes first. Recheck the vector count as part of the completion update.
        if (await Owned(job)
            .Where(x => CurrentChunkSets(db).Any(set =>
                set.Id == x.ChunkSetId &&
                set.OrganizationId == x.OrganizationId &&
                set.ChunkCount == db.DocumentChunkEmbeddings.Count(e =>
                    e.OrganizationId == x.OrganizationId &&
                    e.ChunkSetId == x.ChunkSetId &&
                    e.EmbeddingProfileId == x.EmbeddingProfileId)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, DocumentEmbeddingStatus.Completed)
                .SetProperty(x => x.CompletedAtUtc, now)
                .SetProperty(x => x.LeaseOwner, (Guid?)null)
                .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null)
                .SetProperty(x => x.LastError, (string?)null), ct) != 1)
        {
            throw new EmbeddingLeaseLostException();
        }

        // The scheduler uses this receipt to recognize completed work after job history is cleaned up.
        var receipt = new DocumentEmbeddingCompletion
        {
            OrganizationId = job.OrganizationId,
            DocumentId = job.DocumentId,
            ChunkSetId = job.ChunkSetId,
            EmbeddingProfileId = job.EmbeddingProfileId,
            CompletedAtUtc = now
        };

        db.DocumentEmbeddingCompletions.Add(receipt);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            db.Entry(receipt).State = EntityState.Detached;
        }
    }

    // Waiting for deployment capacity gives back the attempt counted when the worker claimed the job.
    public Task DeferAsync(DocumentEmbeddingJob job, DateTime untilUtc, CancellationToken ct) =>
        Owned(job).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, DocumentEmbeddingStatus.Pending)
            .SetProperty(x => x.NextAttemptAt, untilUtc)
            .SetProperty(x => x.Attempts, x => x.Attempts - 1)
            .SetProperty(x => x.LastError, "deployment_rate_limit")
            .SetProperty(x => x.LeaseOwner, (Guid?)null)
            .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null), ct);

    public Task CancelAsync(DocumentEmbeddingJob job, CancellationToken ct) =>
        Owned(job).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, DocumentEmbeddingStatus.Cancelled)
            .SetProperty(x => x.CompletedAtUtc, clock.GetUtcNow().UtcDateTime)
            .SetProperty(x => x.LastError, "source_deleted_or_superseded")
            .SetProperty(x => x.LeaseOwner, (Guid?)null)
            .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null), ct);

    public Task FailAsync(DocumentEmbeddingJob job, EmbeddingException error, CancellationToken ct)
    {
        var exhausted = job.Attempts >= worker.Value.MaxAttempts;
        var delay = Math.Min(worker.Value.RetryMaxSeconds, worker.Value.RetryBaseSeconds * Math.Pow(2, Math.Min(job.Attempts - 1, 20)));

        // Spread retries across workers and wait at least as long as Azure requested.
        delay = Math.Max(delay * (0.75 + Random.Shared.NextDouble() * 0.25), error.RetryAfter?.TotalSeconds ?? 0);
        var status = !error.Transient
            ? DocumentEmbeddingStatus.Failed
            : exhausted
                ? DocumentEmbeddingStatus.DeadLetter
                : DocumentEmbeddingStatus.Pending;

        return Owned(job).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.Status, status)
            .SetProperty(x => x.LastError, error.ErrorCode)
            .SetProperty(x => x.NextAttemptAt, clock.GetUtcNow().UtcDateTime.AddSeconds(delay))
            .SetProperty(x => x.CompletedAtUtc, status == DocumentEmbeddingStatus.Pending ? (DateTime?)null : clock.GetUtcNow().UtcDateTime)
            .SetProperty(x => x.LeaseOwner, (Guid?)null)
            .SetProperty(x => x.LeaseExpiresAt, (DateTime?)null), ct);
    }

    public async Task<DateTime?> ReserveRateAsync(int tokens, CancellationToken ct)
    {
        // Keep the rate transaction and its retries independent of the caller's tracked changes.
        await using var rateDb = new KnowledgeDbContext(db.ContextOptions);
        var now = clock.GetUtcNow().UtcDateTime;
        var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Utc);
        var key = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(options.Value.Endpoint.ToLowerInvariant() + "\n" + options.Value.DeploymentName)));

        for (var attempt = 0; ; attempt++)
        {
            EmbeddingDeploymentWindow? record = null;

            try
            {
                // Keep the rate check and update in one transaction across callers.
                await using var tx = await rateDb.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

                // Include the previous minute in full. This conservatively bounds every rolling
                // 60-second interval, including requests straddling a calendar-minute boundary.
                var windows = await rateDb.EmbeddingDeploymentWindows
                    .Where(x =>
                        x.DeploymentKey == key &&
                        x.WindowStartUtc >= start.AddMinutes(-1) &&
                        x.WindowStartUtc <= start)
                    .ToListAsync(ct);

                record = windows.SingleOrDefault(x => x.WindowStartUtc == start);
                if (record is null)
                {
                    record = new EmbeddingDeploymentWindow
                    {
                        DeploymentKey = key,
                        WindowStartUtc = start
                    };

                    rateDb.EmbeddingDeploymentWindows.Add(record);
                }

                if (windows.Sum(x => x.Requests) >= options.Value.RequestsPerMinute ||
                    windows.Sum(x => x.Tokens) + tokens > options.Value.TokensPerMinute)
                {
                    return start.AddMinutes(1);
                }

                record.Requests++;
                record.Tokens += tokens;

                await rateDb.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                
                return null;
            }
            catch (Exception ex) when (attempt < 5 && IsConflict(ex))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(20, 80) * (attempt + 1)), ct);
            }
            finally
            {
                // A retry must reload the rate windows, including changes committed by other callers.
                rateDb.ChangeTracker.Clear();
            }
        }
    }

    private static bool IsConflict(Exception ex) =>
        ex is SqlException sql && sql.Number is 1205 or 2601 or 2627 or 3960 ||
        ex.InnerException is not null && IsConflict(ex.InnerException);

    public async Task CleanupAsync(CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-worker.Value.CompletedRetentionDays);
        var ids = await db.DocumentEmbeddingJobs
            .Where(x => x.Status == DocumentEmbeddingStatus.Completed && x.CompletedAtUtc < cutoff)
            .OrderBy(x => x.CompletedAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => x.Id)
            .Take(worker.Value.MaintenanceBatchSize)
            .ToListAsync(ct);

        await db.DocumentEmbeddingJobs
            .Where(x => ids.Contains(x.Id) && x.Status == DocumentEmbeddingStatus.Completed)
            .ExecuteDeleteAsync(ct);

        var oldWindows = await db.EmbeddingDeploymentWindows
            .Where(x => x.WindowStartUtc < cutoff)
            .OrderBy(x => x.WindowStartUtc)
            .Take(worker.Value.MaintenanceBatchSize)
            .ToListAsync(ct);

        db.EmbeddingDeploymentWindows.RemoveRange(oldWindows);
        await db.SaveChangesAsync(ct);

        if (worker.Value.UsageRetentionDays is { } retentionDays)
        {
            await CleanupUsageAsync(clock.GetUtcNow().UtcDateTime.AddDays(-retentionDays), ct);
        }
    }

    private async Task CleanupUsageAsync(DateTime cutoff, CancellationToken ct)
    {
        try
        {
            var expiredRequests = db.DocumentEmbeddingUsage
                .Where(item => item.RecordedAtUtc < cutoff)
                .OrderBy(item => item.RecordedAtUtc)
                .ThenBy(item => item.RequestId)
                .Select(item => item.RequestId)
                .Take(worker.Value.MaintenanceBatchSize);

            await db.DocumentEmbeddingUsage
                .Where(item => expiredRequests.Contains(item.RequestId))
                .ExecuteDeleteAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Could not clean up expired embedding token statistics.");
        }
    }
}
