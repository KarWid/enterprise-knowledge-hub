using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed record ChatCitationResponse(
    [property: Required] string Id,
    [property: Required] Guid DocumentId,
    [property: Required] string DocumentTitle,
    [property: Required] Guid ChunkId,
    string? SectionPath,
    [property: Required] string Text);
