namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public enum DocumentChunkingStatus { Pending, Processing, Completed, Failed, DeadLetter }

// Tracks chunking for one extraction and configuration. Once completed, its ID identifies the published chunk set.
public sealed class DocumentChunkingJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid ExtractionId { get; set; }
    public string SourceETag { get; set; } = string.Empty;
    public string FormatId { get; set; } = string.Empty;
    public string ChunkerVersion { get; set; } = string.Empty;
    public string ConfigurationKey { get; set; } = string.Empty;
    public string? DocumentTitle { get; set; }
    public int TargetTokens { get; set; }
    public int MaxTokens { get; set; }
    public int OverlapTokens { get; set; }
    public int MaxChunksPerDocument { get; set; }
    public int MaxSourceCharacters { get; set; }
    public DocumentChunkingStatus Status { get; set; }
    public int? ChunkCount { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public Guid? LeaseOwner { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? LastError { get; set; }
}
