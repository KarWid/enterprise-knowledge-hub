namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;

public interface IKnowledgeRetriever
{
    public const int DefaultLimit = 5;
    public const int MaximumLimit = 20;

    /// <summary>Finds passages for the caller's authorized current Organization.</summary>
    Task<IReadOnlyList<KnowledgePassage>> SearchAsync(string question, CancellationToken cancellationToken, int limit = DefaultLimit);

    /// <summary>Finds authorized passages and reports query embedding tokens received from the provider.</summary>
    Task<IReadOnlyList<KnowledgePassage>> SearchWithUsageAsync(
        string question,
        Func<long, Task> recordUsageAsync,
        CancellationToken cancellationToken,
        int limit = DefaultLimit) =>
        SearchAsync(question, cancellationToken, limit);

    /// <summary>Returns cited chunks still searchable in the caller's authorized current Organization.</summary>
    Task<IReadOnlyList<Guid>> GetSearchableChunkIdsAsync(
        IReadOnlyCollection<Guid> chunkIds, 
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);
}
