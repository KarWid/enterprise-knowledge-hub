using Microsoft.Data.SqlTypes;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

internal sealed class SearchablePassage
{
    public Guid DocumentId { get; init; }
    public required string DocumentTitle { get; init; }
    public Guid ChunkId { get; init; }
    public string? SectionPath { get; init; }
    public required string Text { get; init; }
    public SqlVector<float> Vector { get; init; }
}
