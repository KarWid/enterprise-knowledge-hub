using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed class DocumentEmbeddingProcessor(
    IEmbeddingJobStore store,
    EmbeddingInputBuilder builder,
    IEmbeddingProvider provider,
    IOptions<EmbeddingOptions> options)
{
    public async Task ProcessAsync(DocumentEmbeddingJob job, CancellationToken ct)
    {
        var activeProfileId = EmbeddingProfile.Create(options.Value).Id;
        if (job.EmbeddingProfileId != activeProfileId)
        {
            throw new EmbeddingException("profile_unavailable", false);
        }

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var source = await store.GetSourceAsync(job, ct);
            if (source is null)
            {
                await store.CancelAsync(job, ct);
                return;
            }

            // Saved embeddings are checkpoints. Start each batch at the first chunk still missing a vector.
            var chunks = await store.ReadChunksAsync(job, afterOrdinal: -1, missingOnly: true, options.Value.BatchSize, ct);
            if (chunks.Count == 0)
            {
                // An existing vector counts toward completion only if its saved hash matches the current input.
                await VerifyCheckpointsAsync(job, source, ct);
                await store.CompleteAsync(job, ct);
                return;
            }

            var inputs = new List<EmbeddingInput>();
            var batchTokenCount = 0;

            foreach (var chunk in chunks)
            {
                var input = builder.Build(chunk.Id, source.Title, chunk.HeadingPath, chunk.Content, options.Value.MaxInputTokens);
                if (batchTokenCount + input.Tokens > options.Value.MaxRequestTokens)
                {
                    // This chunk remains eligible for the next batch.
                    break;
                }

                inputs.Add(input);
                batchTokenCount += input.Tokens;
            }

            var retryAt = await store.ReserveRateAsync(batchTokenCount, ct);
            if (retryAt.HasValue)
            {
                await store.DeferAsync(job, retryAt.Value, ct);
                return;
            }

            // Recheck the source and lease immediately before sending the batch.
            if (await store.GetSourceAsync(job, ct) is null)
            {
                await store.CancelAsync(job, ct);
                return;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.RequestTimeoutSeconds));
            
            var requestId = Guid.NewGuid();
            var batch = await provider.GenerateAsync(inputs.Select(input => input.Text).ToArray(), timeout.Token);

            // Azure may report token usage even when the returned vectors fail validation.
            await store.RecordUsageAsync(job, requestId, batch.InputTokens, batch.ProviderRequestId);

            if (batch.ValidationError is not null)
            {
                throw new EmbeddingException(batch.ValidationError, false);
            }

            ValidateResponse(batch.Vectors, inputs.Count, options.Value.Dimensions);
            ct.ThrowIfCancellationRequested();

            // The document could have been deleted or re-chunked during the Azure call.
            if (await store.GetSourceAsync(job, ct) is null)
            {
                await store.CancelAsync(job, ct);
                return;
            }

            await store.SaveBatchAsync(job, inputs, batch.Vectors, ct);
        }
    }

    private async Task VerifyCheckpointsAsync(DocumentEmbeddingJob job, EmbeddingSource source, CancellationToken ct)
    {
        var lastVerifiedOrdinal = -1;
        var verifiedChunkCount = 0;

        while (true)
        {
            var chunks = await store.ReadChunksAsync(job, lastVerifiedOrdinal, missingOnly: false, options.Value.BatchSize, ct);
            if (chunks.Count == 0)
            {
                break;
            }

            foreach (var chunk in chunks)
            {
                var input = builder.Build(chunk.Id, source.Title, chunk.HeadingPath, chunk.Content, options.Value.MaxInputTokens);
                if (chunk.SavedHash != input.Hash)
                {
                    throw new EmbeddingException("stale_input_hash_rebuild_profile", false);
                }

                lastVerifiedOrdinal = chunk.Ordinal;
                verifiedChunkCount++;
            }
        }

        if (verifiedChunkCount != source.ExpectedChunks)
        {
            throw new EmbeddingException("chunk_set_count_mismatch", false);
        }
    }

    internal static void ValidateResponse(IReadOnlyList<IndexedEmbedding> items, int expected, int dimensions)
    {
        if (items.Count != expected)
        {
            throw new EmbeddingException("invalid_response_count", false);
        }

        // The store maps each vector to an input by index. Every input must have exactly one valid index.
        var indexes = new HashSet<int>();
        foreach (var item in items)
        {
            if (item.Index < 0 || item.Index >= expected || !indexes.Add(item.Index))
            {
                throw new EmbeddingException("invalid_response_indexes", false);
            }

            if (item.Vector.Length != dimensions)
            {
                throw new EmbeddingException("invalid_response_dimensions", false);
            }

            foreach (var value in item.Vector.Span)
            {
                if (!float.IsFinite(value))
                {
                    throw new EmbeddingException("non_finite_vector", false);
                }
            }
        }
    }
}
