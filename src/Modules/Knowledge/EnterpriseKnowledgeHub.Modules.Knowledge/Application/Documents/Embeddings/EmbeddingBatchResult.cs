namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed record EmbeddingBatchResult(
    IReadOnlyList<IndexedEmbedding> Vectors,
    long? InputTokens,
    string? ProviderRequestId,
    string? ValidationError = null);
