namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed class EmbeddingDeploymentException(string errorCode, bool transient, TimeSpan? retryAfter = null)
    : EmbeddingException(errorCode, transient, retryAfter)
{
    public int? HttpStatusCode { get; init; }
    public string? DiagnosticDetail { get; init; }
}
