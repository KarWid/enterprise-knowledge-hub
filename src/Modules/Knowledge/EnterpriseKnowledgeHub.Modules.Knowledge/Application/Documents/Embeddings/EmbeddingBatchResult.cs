namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed record EmbeddingBatchResult(
    IReadOnlyList<IndexedEmbedding> Vectors,
    long? InputTokens,
    string? ProviderRequestId,
    string? ValidationError = null)
{
    internal void Validate(int expectedCount, int dimensions)
    {
        if (ValidationError is not null)
        {
            throw new EmbeddingException(ValidationError, false);
        }

        if (Vectors.Count != expectedCount)
        {
            throw new EmbeddingException("invalid_response_count", false);
        }

        // Every input must have exactly one valid index even when the response arrives out of order.
        var indexes = new HashSet<int>();
        foreach (var item in Vectors)
        {
            if (item.Index < 0 || item.Index >= expectedCount || !indexes.Add(item.Index))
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
