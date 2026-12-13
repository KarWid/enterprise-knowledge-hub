using System.ComponentModel.DataAnnotations;

namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed record AskQuestionRequest([Required] string Question);
