using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application;

internal sealed record AskQuestion(string Question) : IRequest<AskQuestionResult>;

internal sealed record AskQuestionResult(string Answer, IReadOnlyList<ChatCitation> Citations);

internal sealed record ChatCitation(string Id, KnowledgePassage Passage);
