namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

// The scheduler uses this record to skip chunk sets whose successful jobs have been cleaned up.
public sealed class DocumentEmbeddingCompletion
{
    public Guid OrganizationId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ChunkSetId { get; set; }
    public string EmbeddingProfileId { get; set; } = "";
    public DateTime CompletedAtUtc { get; set; }
}
