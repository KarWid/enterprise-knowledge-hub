using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed class ConversationQuestionRequest
{
    [Required, StringLength(4000)]
    public required string Question { get; init; }
}
