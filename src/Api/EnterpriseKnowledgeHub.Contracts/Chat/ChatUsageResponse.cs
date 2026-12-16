using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed record ChatUsageResponse([property: Required] IReadOnlyList<ChatUserUsageResponse> Users);

public sealed record ChatUserUsageResponse(
    [property: Required] Guid UserId,
    [property: Required] long QueryEmbeddingTokens,
    [property: Required] long GenerationInputTokens,
    [property: Required] long GenerationOutputTokens);
