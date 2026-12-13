namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;

public sealed record KnowledgePassage(
    Guid DocumentId,
    string DocumentTitle,
    Guid ChunkId,
    string? SectionPath,
    string Text,
    double Distance);
