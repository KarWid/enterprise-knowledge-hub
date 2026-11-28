using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Chunking;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public interface IDocumentChunkingQueue
{
    /// <summary>Claims eligible chunking work with a lease, or returns null when none can be claimed.</summary>
    Task<DocumentChunking?> ClaimAsync(CancellationToken cancellationToken);

    /// <summary>Publishes the chunks and title snapshot and schedules embedding work when enabled. Returns one when completed or zero when the lease or source is no longer valid.</summary>
    Task<int> CompleteAsync(DocumentChunking work, IReadOnlyList<DocumentChunkContent> chunks, CancellationToken cancellationToken);
    
    /// <summary>Marks the leased work as failed and returns the number of rows updated.</summary>
    Task<int> FailAsync(DocumentChunking work, string errorCode, CancellationToken cancellationToken);
    
    /// <summary>Reschedules the leased work or moves it to dead letter when attempts are exhausted. Returns the number of rows updated.</summary>
    Task<int> RetryAsync(DocumentChunking work, string errorCode, CancellationToken cancellationToken);
}
