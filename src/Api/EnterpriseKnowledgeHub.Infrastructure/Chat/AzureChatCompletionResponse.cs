using System.Text.Json;

namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed record AzureChatCompletionResponse(JsonElement? Choices, JsonElement? Usage);
