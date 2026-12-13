namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

// The scheduler and retrieval use this receipt after completed job history is cleaned up.
public sealed class DocumentEmbeddingCompletion
{
    public Guid OrganizationId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ChunkSetId { get; set; }
    public string EmbeddingProfileId { get; set; } = "";
    public DateTime CompletedAtUtc { get; set; }
}
