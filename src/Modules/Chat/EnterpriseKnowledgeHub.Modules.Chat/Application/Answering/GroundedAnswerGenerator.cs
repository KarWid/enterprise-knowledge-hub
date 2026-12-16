using System.Text.RegularExpressions;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;

namespace EnterpriseKnowledgeHub.Modules.Chat.Application.Answering;

internal sealed partial class GroundedAnswerGenerator(
    IKnowledgeRetriever knowledgeRetriever,
    IChatInstructionProvider chatInstructionProvider,
    IChatCompletionProvider chatCompletionProvider)
{
    private const string InsufficientKnowledge = "I couldn't find enough information in the Organization's knowledge to answer.";

    public async Task<AskQuestionResult> GenerateAsync(
        string question,
        IReadOnlyList<ChatHistoryTurn> history,
        Func<long, Task> recordEmbeddingUsageAsync,
        Func<ChatTokenUsage, Task> recordGenerationUsageAsync,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (!chatCompletionProvider.IsConfigured)
        {
            throw new ChatCompletionException("chat_not_configured", unavailable: true);
        }

        var resolvedQuestion = await ResolveQuestionAsync(
            question, 
            history, 
            recordGenerationUsageAsync, 
            cancellationToken);

        var passages = await knowledgeRetriever.SearchWithUsageAsync(
            resolvedQuestion ?? question, 
            recordEmbeddingUsageAsync, 
            cancellationToken);
       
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

        var completion = await chatCompletionProvider.CompleteWithUsageAsync(
            chatInstructionProvider.GetSystemInstruction(),
            question,
            sources,
            KnowledgeAnswer.ResponseSchema,
            [],
            recordGenerationUsageAsync,
            cancellationToken,
            resolvedQuestion: resolvedQuestion);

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

    private async Task<string?> ResolveQuestionAsync(
        string question,
        IReadOnlyList<ChatHistoryTurn> history,
        Func<ChatTokenUsage, Task> recordUsageAsync,
        CancellationToken cancellationToken)
    {
        if (history.Count == 0)
        {
            return null;
        }

        var rewrite = await chatCompletionProvider.CompleteWithUsageAsync(
            ChatSearchQuery.Instruction, 
            question, 
            [], 
            ChatSearchQuery.ResponseSchema, 
            history,
            recordUsageAsync, 
            cancellationToken);

        var resolvedQuestion = rewrite?.Question?.Trim();
        
        return resolvedQuestion is { Length: > 0 and <= 4000 } ? resolvedQuestion : null;
    }

    [GeneratedRegex(@"\[(S[0-9]+)\]")]
    private static partial Regex CitationMarker();
}
