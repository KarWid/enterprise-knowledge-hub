using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

internal sealed class EmbeddingJobScheduler(
    KnowledgeDbContext db,
    IOptions<EmbeddingOptions> options,
    IOptions<DocumentEmbeddingWorkerOptions> worker,
    TimeProvider clock) : IEmbeddingJobScheduler
{
    public async Task DiscoverAsync(CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var profile = EmbeddingProfile.Create(options.Value);

        // Pick up existing chunk sets in bounded pages. Completion receipts outlive job history.
        var sources = await EmbeddingJobStore.CurrentChunkSets(db)
            .Where(set =>
                !db.DocumentEmbeddingJobs.Any(job =>
                    job.OrganizationId == set.OrganizationId &&
                    job.ChunkSetId == set.Id &&
                    job.EmbeddingProfileId == profile.Id) &&
                !db.DocumentEmbeddingCompletions.Any(receipt =>
                    receipt.OrganizationId == set.OrganizationId &&
                    receipt.ChunkSetId == set.Id &&
                    receipt.EmbeddingProfileId == profile.Id))
            .OrderBy(set => set.CompletedAt)
            .ThenBy(set => set.Id)
            .Select(set => set.Id)
            .Take(worker.Value.MaintenanceBatchSize)
            .ToListAsync(ct);

        foreach (var chunkSetId in sources)
        {
            await ScheduleCompletedAsync(chunkSetId, ct);
        }
    }

    public async Task ScheduleCompletedAsync(Guid chunkSetId, CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var profile = EmbeddingProfile.Create(options.Value);
        var hasCompletionReceipt = await db.DocumentEmbeddingCompletions.AnyAsync(
            receipt => receipt.ChunkSetId == chunkSetId && receipt.EmbeddingProfileId == profile.Id, ct);

        if (hasCompletionReceipt || await JobExistsAsync(chunkSetId, profile.Id, ct))
        {
            return;
        }

        // A chunk set discovered earlier may have been superseded or deleted before it is queued.
        var eligibleChunkSet = await EmbeddingJobStore.CurrentChunkSets(db)
            .Where(set => set.Id == chunkSetId)
            .Select(set => new { set.OrganizationId, set.DocumentId })
            .SingleOrDefaultAsync(ct);

        if (eligibleChunkSet is null)
        {
            return;
        }

        var addProfile = !await db.EmbeddingProfiles.AnyAsync(existing => existing.Id == profile.Id, ct);
        if (addProfile)
        {
            db.EmbeddingProfiles.Add(profile);
        }

        var job = new DocumentEmbeddingJob
        {
            OrganizationId = eligibleChunkSet.OrganizationId,
            DocumentId = eligibleChunkSet.DocumentId,
            ChunkSetId = chunkSetId,
            EmbeddingProfileId = profile.Id,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            NextAttemptAt = clock.GetUtcNow().UtcDateTime,
            Status = DocumentEmbeddingStatus.Pending
        };
        db.DocumentEmbeddingJobs.Add(job);

        try
        {
            // Chunk completion calls this with the same DbContext, so the job insert shares its transaction.
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(job).State = EntityState.Detached;
            if (addProfile)
            {
                db.Entry(profile).State = EntityState.Detached;
            }

            // A concurrent scheduler may already have inserted this job.
            if (await JobExistsAsync(chunkSetId, profile.Id, ct))
            {
                return;
            }

            var profileWasInsertedConcurrently = addProfile && await db.EmbeddingProfiles.AnyAsync(
                existing => existing.Id == profile.Id, ct);
            if (!profileWasInsertedConcurrently)
            {
                throw;
            }

            // Another job may have inserted the shared profile. Retry the job insert by itself.
            db.DocumentEmbeddingJobs.Add(job);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.Entry(job).State = EntityState.Detached;
                if (!await JobExistsAsync(chunkSetId, profile.Id, ct))
                {
                    throw;
                }
            }
        }
        finally
        {
            db.Entry(job).State = EntityState.Detached;
            if (addProfile)
            {
                db.Entry(profile).State = EntityState.Detached;
            }
        }
    }

    private Task<bool> JobExistsAsync(Guid chunkSetId, string profileId, CancellationToken ct) =>
        db.DocumentEmbeddingJobs.AnyAsync(job => job.ChunkSetId == chunkSetId && job.EmbeddingProfileId == profileId, ct);
}
