namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed record IndexedEmbedding(int Index, ReadOnlyMemory<float> Vector);

public interface IEmbeddingProvider
{
    /// <summary>Verifies the deployment matches the configured embedding profile.</summary>
    /// <exception cref="EmbeddingDeploymentException">The deployment failed a readiness check.</exception>
    Task ValidateDeploymentAsync(CancellationToken cancellationToken);
    Task<EmbeddingBatchResult> GenerateAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken);
}

public class EmbeddingException(string errorCode, bool transient, TimeSpan? retryAfter = null) : Exception(errorCode)
{
    public string ErrorCode { get; } = errorCode;
    public bool Transient { get; } = transient;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public sealed class EmbeddingLeaseLostException() : Exception("embedding_lease_lost");
