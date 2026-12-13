using System.Text.Json.Serialization;

namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed record AzureChatCompletionChoice(
    [property: JsonPropertyName("finish_reason")] string? FinishReason,
    AzureChatCompletionMessage? Message);
