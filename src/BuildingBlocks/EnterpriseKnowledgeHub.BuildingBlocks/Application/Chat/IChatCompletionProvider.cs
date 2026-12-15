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

    /// <summary>Completes a question with conversation context and reports usage received from the provider.</summary>
    Task<TResponse?> CompleteWithUsageAsync<TResponse>(
        string systemInstruction,
        string question,
        IReadOnlyList<ChatSource> sources,
        IChatResponseSchema<TResponse> responseSchema,
        IReadOnlyList<ChatHistoryTurn> history,
        Func<ChatTokenUsage, Task> recordUsageAsync,
        CancellationToken cancellationToken,
        string? resolvedQuestion = null) where TResponse : class =>
        CompleteAsync(systemInstruction, question, sources, responseSchema, cancellationToken);
}
