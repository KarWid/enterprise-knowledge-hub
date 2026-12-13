namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;

public interface IKnowledgeRetriever
{
    public const int DefaultLimit = 5;
    public const int MaximumLimit = 20;

    /// <summary>Finds passages for the caller's authorized current Organization.</summary>
    Task<IReadOnlyList<KnowledgePassage>> SearchAsync(string question, CancellationToken cancellationToken, int limit = DefaultLimit);
}
