using Microsoft.Data.SqlTypes;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

// SQL-specific types are confined to the persistence model, never provider/application contracts.
public sealed class DocumentChunkEmbedding
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ChunkSetId { get; set; }
    public Guid DocumentChunkId { get; set; }
    public string EmbeddingProfileId { get; set; } = "";
    public string InputHash { get; set; } = "";
    public SqlVector<float> Vector { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
