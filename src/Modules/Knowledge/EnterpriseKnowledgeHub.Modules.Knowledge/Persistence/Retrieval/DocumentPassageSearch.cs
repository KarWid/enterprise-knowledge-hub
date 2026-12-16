using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Retrieval;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

internal sealed class DocumentPassageSearch(KnowledgeDbContext db) : IDocumentPassageSearch
{
    public async Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        Guid organizationId,
        string profileId,
        ReadOnlyMemory<float> vector,
        int limit,
        CancellationToken cancellationToken)
    {
        var questionVector = new SqlVector<float>(vector);
        var query =
            from passage in SearchablePassages(organizationId, profileId)
            let distance = EF.Functions.VectorDistance("cosine", passage.Vector, questionVector)
            orderby distance, passage.ChunkId
            select new KnowledgePassage(
                passage.DocumentId, passage.DocumentTitle, passage.ChunkId, passage.SectionPath, passage.Text, distance);

        return await query.Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetSearchableChunkIdsAsync(
        Guid organizationId, string profileId, 
        IReadOnlyCollection<Guid> chunkIds, 
        CancellationToken cancellationToken)
    {
        return await SearchablePassages(organizationId, profileId)
            .Where(passage => chunkIds.Contains(passage.ChunkId))
            .Select(passage => passage.ChunkId)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<SearchablePassage> SearchablePassages(Guid organizationId, string profileId)
    {
        var currentChunkSets = EmbeddingJobStore.CurrentChunkSets(db);

        // Knowledge.Search grants access to eligible passages in the authorized Organization.
        return
            from embedding in db.DocumentChunkEmbeddings
            where embedding.OrganizationId == organizationId && embedding.EmbeddingProfileId == profileId
            join document in db.Documents
                on new { embedding.OrganizationId, Id = embedding.DocumentId }
                equals new { document.OrganizationId, document.Id }
            join chunk in db.DocumentChunks
                on new { embedding.OrganizationId, embedding.DocumentId, embedding.ChunkSetId, Id = embedding.DocumentChunkId }
                equals new { chunk.OrganizationId, chunk.DocumentId, ChunkSetId = chunk.ChunkingId, chunk.Id }
            where currentChunkSets.Any(set => set.OrganizationId == embedding.OrganizationId && set.DocumentId == embedding.DocumentId && set.Id == embedding.ChunkSetId)
            where db.DocumentEmbeddingCompletions.Any(receipt => 
                receipt.OrganizationId == embedding.OrganizationId
                && receipt.DocumentId == embedding.DocumentId 
                && receipt.ChunkSetId == embedding.ChunkSetId
                && receipt.EmbeddingProfileId == embedding.EmbeddingProfileId)
            select new SearchablePassage
            {
                DocumentId = document.Id,
                DocumentTitle = document.Name,
                ChunkId = chunk.Id,
                SectionPath = chunk.HeadingPath,
                Text = chunk.Content,
                Vector = embedding.Vector
            };
    }
}
