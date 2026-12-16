using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;

internal sealed record KnowledgeAnswer(string Answer, IReadOnlyList<string> SourceIds)
{
    internal static ChatResponseSchema<KnowledgeAnswer> ResponseSchema { get; } = new(
        "knowledge_answer",
        """
        {
            "type": "object",
            "properties": {
                "answer": { "type": "string" },
                "sourceIds": { "type": "array", "items": { "type": "string" } }
            },
            "required": ["answer", "sourceIds"],
            "additionalProperties": false
        }
        """);
}
