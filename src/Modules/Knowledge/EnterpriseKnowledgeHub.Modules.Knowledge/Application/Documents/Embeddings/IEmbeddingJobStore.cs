using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public interface IEmbeddingJobScheduler
{
    /// <summary>Queues one job for the completed, current chunk set and active embedding profile when needed. Participates in the chunking transaction when called with the same DbContext.</summary>
    Task ScheduleCompletedAsync(Guid chunkSetId, CancellationToken cancellationToken);

    /// <summary>Finds and queues a bounded batch of current chunk sets that still need a job for the active profile.</summary>
    Task DiscoverAsync(CancellationToken cancellationToken);
}

public sealed record EmbeddingChunkSource(Guid Id, int Ordinal, string Content, string? HeadingPath, string? SavedHash);
public sealed record EmbeddingSource(string? Title, int ExpectedChunks);

public interface IEmbeddingJobStore
{
    /// <summary>Claims an eligible job with a lease, or returns null when none can be claimed.</summary>
    Task<DocumentEmbeddingJob?> ClaimAsync(CancellationToken cancellationToken);

    /// <summary>Extends the lease and reports whether the worker still owns it.</summary>
    Task<bool> RenewAsync(DocumentEmbeddingJob job, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies the job's lease and looks up the exact chunk set by the job's organization,
    /// document, and chunk set IDs.
    /// </summary>
    /// <returns>
    /// The saved document title and total chunk count if that chunk set is still current.
    /// Returns <see langword="null"/> if the chunk set is missing or no longer current.
    /// </returns>
    /// <exception cref="EmbeddingLeaseLostException">The worker no longer owns the job's active lease.</exception>
    Task<EmbeddingSource?> GetSourceAsync(DocumentEmbeddingJob job, CancellationToken cancellationToken);

    /// <summary>Reads a page of chunks after the given ordinal, optionally limiting it to chunks without saved embeddings.</summary>
    Task<IReadOnlyList<EmbeddingChunkSource>> ReadChunksAsync(DocumentEmbeddingJob job, int afterOrdinal, bool missingOnly, int limit, CancellationToken cancellationToken);

    /// <summary>Attempts to record provider-reported input tokens once per request, including when the returned vectors cannot be used.</summary>
    Task RecordUsageAsync(DocumentEmbeddingJob job, Guid requestId, long? inputTokens, string? providerRequestId);

    /// <summary>Persists the validated batch under the active lease so later attempts can resume from the saved results.</summary>
    Task SaveBatchAsync(DocumentEmbeddingJob job, IReadOnlyList<EmbeddingInput> inputs, IReadOnlyList<IndexedEmbedding> vectors, CancellationToken cancellationToken);

    /// <summary>Marks the leased job complete and saves a completion receipt after the processor verifies all expected results.</summary>
    Task CompleteAsync(DocumentEmbeddingJob job, CancellationToken cancellationToken);

    /// <summary>Releases the lease and makes the job eligible again at the specified UTC time.</summary>
    Task DeferAsync(DocumentEmbeddingJob job, DateTime untilUtc, CancellationToken cancellationToken);

    /// <summary>Records a processing failure and applies the retry or terminal status appropriate to the error.</summary>
    Task FailAsync(DocumentEmbeddingJob job, EmbeddingException exception, CancellationToken cancellationToken);
    
    /// <summary>Cancels the job while the caller still owns its lease.</summary>
    Task CancelAsync(DocumentEmbeddingJob job, CancellationToken cancellationToken);

    /// <summary>Reserves deployment rate capacity, returning null on success or the next eligible UTC time when capacity is unavailable.</summary>
    Task<DateTime?> ReserveRateAsync(int tokens, CancellationToken cancellationToken);
    
    /// <summary>Removes eligible job, deployment rate, and usage records in bounded batches according to retention settings.</summary>
    Task CleanupAsync(CancellationToken cancellationToken);
}
