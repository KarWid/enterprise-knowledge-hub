namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

public interface IChatCompletionProvider
{
    bool IsConfigured { get; }

    Task<TResponse?> CompleteAsync<TResponse>(
        string systemInstruction,
        string question,
        IReadOnlyList<ChatSource> sources,
        IChatResponseSchema<TResponse> responseSchema,
        CancellationToken cancellationToken) where TResponse : class;
}
