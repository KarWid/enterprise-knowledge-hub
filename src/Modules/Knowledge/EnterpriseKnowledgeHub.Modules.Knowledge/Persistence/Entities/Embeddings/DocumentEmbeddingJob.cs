namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public sealed class DocumentEmbeddingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ChunkSetId { get; set; }
    public string EmbeddingProfileId { get; set; } = "";
    public DocumentEmbeddingStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public Guid? LeaseOwner { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public string? LastError { get; set; }
}
