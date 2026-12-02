namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed class DocumentEmbeddingWorkerOptions
{
    public const string SectionName = "DocumentEmbeddingWorker";
    public bool Enabled { get; set; } = true;
    public int PollSeconds { get; set; } = 60;
    public int Concurrency { get; set; } = 2;
    public int LeaseSeconds { get; set; } = 120;
    public int RenewalSeconds { get; set; } = 30;
    public int MaxAttempts { get; set; } = 8;
    public int RetryBaseSeconds { get; set; } = 10;
    public int RetryMaxSeconds { get; set; } = 600;
    public int CompletedRetentionDays { get; set; } = 30;
    public int? UsageRetentionDays { get; set; }
    public int MaintenanceBatchSize { get; set; } = 100;

    public bool IsValid() => PollSeconds is >= 1 and <= 3600 && Concurrency is >= 1 and <= 16 &&
        LeaseSeconds is >= 30 and <= 3600 && RenewalSeconds >= 1 && RenewalSeconds * 3 <= LeaseSeconds &&
        MaxAttempts is >= 1 and <= 30 && RetryBaseSeconds >= 1 && RetryMaxSeconds >= RetryBaseSeconds && RetryMaxSeconds <= 86400 &&
        CompletedRetentionDays is >= 1 and <= 3650 && (UsageRetentionDays is null or >= 1 and <= 3650) &&
        MaintenanceBatchSize is >= 1 and <= 1000;
}
