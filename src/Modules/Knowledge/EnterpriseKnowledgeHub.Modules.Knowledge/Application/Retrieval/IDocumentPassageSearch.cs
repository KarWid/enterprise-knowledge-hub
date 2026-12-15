using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Retrieval;

internal interface IDocumentPassageSearch
{
    Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        Guid organizationId,
        string profileId,
        ReadOnlyMemory<float> vector,
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetSearchableChunkIdsAsync(
        Guid organizationId, 
        string profileId, 
        IReadOnlyCollection<Guid> chunkIds, 
        CancellationToken cancellationToken);
}
