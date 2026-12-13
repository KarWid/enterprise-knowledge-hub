using System.Text.RegularExpressions;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using Mediator;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application;

internal sealed partial class AskQuestionHandler(
    IKnowledgeRetriever knowledgeRetriever,
    IChatInstructionProvider instructionProvider,
    IChatCompletionProvider completionProvider) : IRequestHandler<AskQuestion, AskQuestionResult>
{
    private const string InsufficientKnowledge = "I couldn't find enough information in the Organization's knowledge to answer.";

    public async ValueTask<AskQuestionResult> Handle(AskQuestion request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Question);
        if (!completionProvider.IsConfigured)
        {
            throw new ChatCompletionException("chat_not_configured", unavailable: true);
        }

        var question = request.Question.Trim();
        var passages = await knowledgeRetriever.SearchAsync(question, cancellationToken);
        if (passages.Count == 0)
        {
            return new AskQuestionResult(InsufficientKnowledge, []);
        }

        var passagesById = passages
            .Select((passage, index) => new ChatCitation($"S{index + 1}", passage))
            .ToDictionary(citation => citation.Id, citation => citation.Passage, StringComparer.Ordinal);

        var sources = passagesById
            .Select(source => new ChatSource(source.Key, source.Value.DocumentTitle, source.Value.SectionPath, source.Value.Text))
            .ToArray();

        var completion = await completionProvider.CompleteAsync(
            instructionProvider.GetSystemInstruction(),
            question,
            sources,
            KnowledgeAnswer.ResponseSchema,
            cancellationToken);

        if (completion is null)
        {
            return new AskQuestionResult(InsufficientKnowledge, []);
        }

        if (completion.Answer is null || completion.SourceIds is null || completion.SourceIds.Any(string.IsNullOrWhiteSpace))
        {
            throw new ChatCompletionException("chat_invalid_response");
        }

        var sourceIds = completion.SourceIds.ToHashSet(StringComparer.Ordinal);
        var inlineSourceIds = CitationMarker().Matches(completion.Answer).Select(match => match.Groups[1].Value);

        if (string.IsNullOrWhiteSpace(completion.Answer) 
            || sourceIds.Count == 0
            || !sourceIds.SetEquals(inlineSourceIds)
            || sourceIds.Any(id => !passagesById.ContainsKey(id)))
        {
            return new AskQuestionResult(InsufficientKnowledge, []);
        }

        var citations = completion
            .SourceIds
            .Distinct(StringComparer.Ordinal)
            .Select(id => new ChatCitation(id, passagesById[id]))
            .ToArray();
            
        return new AskQuestionResult(completion.Answer.Trim(), citations);
    }

    [GeneratedRegex(@"\[(S[0-9]+)\]")]
    private static partial Regex CitationMarker();
}
