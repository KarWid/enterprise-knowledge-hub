using System.Text.Json.Serialization;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed record ChatUserInput(
    string Question,
    IReadOnlyList<ChatSource> Sources,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ChatHistoryTurn>? History = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResolvedQuestion = null);
