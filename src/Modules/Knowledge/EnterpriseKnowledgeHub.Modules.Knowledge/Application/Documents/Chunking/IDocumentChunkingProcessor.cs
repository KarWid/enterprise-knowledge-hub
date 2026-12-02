using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Chunking;

public interface IDocumentChunkingProcessor
{
    Task ProcessAsync(DocumentChunkingJob work, CancellationToken cancellationToken);
}
