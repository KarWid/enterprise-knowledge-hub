using EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Retrieval;

internal sealed class DocumentKnowledgeRetriever(
    IKnowledgeSearchAccessService knowledgeSearchAccessService,
    IEmbeddingTokenizer embeddingTokenizer,
    IEmbeddingProvider embeddingProvider,
    IEmbeddingJobStore embeddingJobStore,
    IDocumentPassageSearch documentPassageSearch,
    IOptions<EmbeddingOptions> embeddingOptions,
    TimeProvider timeProvider) : IKnowledgeRetriever
{
    private const int MaximumQuestionCharacters = 65_536;

    public Task<IReadOnlyList<KnowledgePassage>> SearchAsync(
        string question,
        CancellationToken cancellationToken,
        int limit) =>
        SearchCoreAsync(question, recordUsageAsync: null, cancellationToken, limit);

    public Task<IReadOnlyList<KnowledgePassage>> SearchWithUsageAsync(
        string question,
        Func<long, Task> recordUsageAsync,
        CancellationToken cancellationToken,
        int limit) =>
        SearchCoreAsync(question, recordUsageAsync, cancellationToken, limit);

    public async Task<IReadOnlyList<Guid>> GetSearchableChunkIdsAsync(
        IReadOnlyCollection<Guid> chunkIds, 
        CancellationToken cancellationToken)
    {
        var organizationId = await knowledgeSearchAccessService.GetSearchableOrganizationIdAsync(cancellationToken);
        var settings = embeddingOptions.Value;
        if (!settings.Enabled || chunkIds.Count == 0)
        {
            return [];
        }

        return await documentPassageSearch.GetSearchableChunkIdsAsync(
            organizationId, EmbeddingProfile.Create(settings).Id, chunkIds, cancellationToken);
    }

    private async Task<IReadOnlyList<KnowledgePassage>> SearchCoreAsync(
        string question,
        Func<long, Task>? recordUsageAsync,
        CancellationToken cancellationToken,
        int limit)
    {
        var authorizedOrganizationId = await knowledgeSearchAccessService.GetSearchableOrganizationIdAsync(cancellationToken);

        if (limit is < 1 or > IKnowledgeRetriever.MaximumLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit,
                $"Limit must be between 1 and {IKnowledgeRetriever.MaximumLimit}.");
        }

        var embeddingSettings = embeddingOptions.Value;
        if (!embeddingSettings.Enabled)
        {
            throw new InvalidOperationException("Embedding inference is disabled.");
        }

        var (preparedQuestion, questionTokenCount) = PrepareQuestion(question, embeddingSettings.MaxInputTokens);
        var activeEmbeddingProfile = EmbeddingProfile.Create(embeddingSettings);

        if (await embeddingJobStore.ReserveRateAsync(questionTokenCount, cancellationToken) is { } retryAtUtc)
        {
            var retryDelay = retryAtUtc - timeProvider.GetUtcNow().UtcDateTime;
            throw new EmbeddingException(
                "embedding_deployment_rate_limited", 
                true,
                retryDelay > TimeSpan.Zero ? retryDelay : TimeSpan.Zero);
        }

        var embedding = await EmbedQuestionAsync(preparedQuestion, embeddingSettings, cancellationToken);
        if (recordUsageAsync is not null && embedding.InputTokens is >= 0)
        {
            await recordUsageAsync(embedding.InputTokens.Value);
        }

        embedding.Validate(expectedCount: 1, dimensions: embeddingSettings.Dimensions);

        return await documentPassageSearch.SearchAsync(
            authorizedOrganizationId, 
            activeEmbeddingProfile.Id, 
            embedding.Vectors[0].Vector,
            limit, 
            cancellationToken);
    }

    private (string PreparedQuestion, int TokenCount) PrepareQuestion(string question, int maximumInputTokens)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (question.Length > MaximumQuestionCharacters)
        {
            throw new ArgumentException($"Question must be at most {MaximumQuestionCharacters} characters.", nameof(question));
        }

        var trimmedQuestion = question.Trim();
        ArgumentException.ThrowIfNullOrEmpty(trimmedQuestion, nameof(question));

        // Embed the question as written, without the document title and section labels used for chunks.
        var tokenCount = embeddingTokenizer.CountTokens(trimmedQuestion);
        if (tokenCount < 1 || tokenCount > maximumInputTokens)
        {
            throw new ArgumentException($"Question must contain between 1 and {maximumInputTokens} tokens.", nameof(question));
        }

        return (trimmedQuestion, tokenCount);
    }

    private async Task<EmbeddingBatchResult> EmbedQuestionAsync(
        string preparedQuestion, 
        EmbeddingOptions embeddingSettings, 
        CancellationToken cancellationToken)
    {
        using var embeddingTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        embeddingTimeout.CancelAfter(TimeSpan.FromSeconds(embeddingSettings.RequestTimeoutSeconds));

        try
        {
            return await embeddingProvider.GenerateAsync([preparedQuestion], embeddingTimeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EmbeddingException("provider_timeout", true);
        }
    }
}
