namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public enum DocumentEmbeddingStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    DeadLetter,
    Cancelled
}
