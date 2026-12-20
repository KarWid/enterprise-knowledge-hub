using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed record ConversationSummaryResponse(
    [property: Required] Guid Id,
    [property: Required] string Title,
    [property: Required] DateTimeOffset CreatedAt,
    [property: Required] DateTimeOffset UpdatedAt);

public sealed record ConversationPageResponse(
    [property: Required] IReadOnlyList<ConversationSummaryResponse> Conversations,
    string? NextCursor);

public sealed record ConversationDetailResponse(
    [property: Required] Guid Id,
    [property: Required] string Title,
    [property: Required] DateTimeOffset CreatedAt,
    [property: Required] DateTimeOffset UpdatedAt,
    [property: Required] IReadOnlyList<ChatTurnResponse> Turns);

public sealed record ChatTurnResponse(
    [property: Required] Guid Id,
    [property: Required] string Question,
    [property: Required] string Answer,
    [property: Required] bool HasSufficientContext,
    [property: Required] IReadOnlyList<ChatCitationResponse> Citations,
    [property: Required] DateTimeOffset CreatedAt);
