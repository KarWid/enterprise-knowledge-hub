using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Organizations.Domain.Enums;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using static EnterpriseKnowledgeHub.IntegrationTests.AssertionMessages;

namespace EnterpriseKnowledgeHub.IntegrationTests.Retrieval;

public sealed class KnowledgeRetrievalTests
{
    [Fact]
    public async Task UnauthenticatedCallerCannotEmbedOrSearch()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.OrganizationOwner);

        // Act
        var search = () => host.SearchAsync(organization, "Where is the handbook?", authenticated: false);

        // Assert
        await AssertWithMessageAsync("An unauthenticated caller must be denied before retrieval.",
            () => Assert.ThrowsAsync<UnauthorizedAccessException>(search));
        
        AssertPreflightStopped(host);
    }

    [Fact]
    public async Task CallerWithoutASelectedOrganizationCannotEmbedOrSearch()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        await host.AddOrganizationAsync("Handbook", OrganizationRole.OrganizationOwner);

        // Act
        var search = () => host.SearchAsync(null, "Where is the handbook?");

        // Assert
        await AssertWithMessageAsync("Retrieval must require a selected Organization even when the caller belongs to one.",
            () => Assert.ThrowsAsync<OrganizationAccessDeniedException>(search));
        AssertPreflightStopped(host);
    }

    [Fact]
    public async Task EmployeeCannotEmbedOrSearchInAnOrganizationTheyDoNotBelongTo()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        await host.AddOrganizationAsync("Employee Organization", OrganizationRole.Employee);
        var selectedOrganization = await host.AddOrganizationAsync("Selected Organization", role: null);
        await host.Embeddings.SeedAsync(1, selectedOrganization);
        await host.Embeddings.RunAsync();

        // Act
        var search = () => host.SearchAsync(selectedOrganization, "Where is the handbook?");

        // Assert
        await AssertWithMessageAsync("An Employee must be denied retrieval in an Organization they do not belong to.",
            () => Assert.ThrowsAsync<OrganizationAccessDeniedException>(search));
        AssertPreflightStopped(host);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t\r\n  ")]
    [InlineData("Where is the handbook?")]
    public async Task EmptyAndOverBudgetQuestionsAreRejectedBeforeInference(string? question)
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        host.Embeddings.Options.MaxInputTokens = 2;

        // Act
        var search = () => host.SearchAsync(organization, question!);

        // Assert
        var exception = await AssertWithMessageAsync("An empty or over-budget question must fail validation.",
            () => Assert.ThrowsAnyAsync<ArgumentException>(search));

        AssertWithMessage("The input validation error must identify the question parameter.",
            () => Assert.Equal("question", exception.ParamName));

        AssertPreflightStopped(host);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task InvalidResultLimitsAreRejectedBeforeInference(int limit)
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);

        // Act
        var search = () => host.SearchAsync(organization, "Where is the handbook?", limit);

        // Assert
        var exception = await AssertWithMessageAsync($"A result limit of {limit} must be rejected.",
            () => Assert.ThrowsAsync<ArgumentOutOfRangeException>(search));

        AssertWithMessage("The input validation error must identify the limit parameter.",
            () => Assert.Equal("limit", exception.ParamName));

        AssertPreflightStopped(host);
    }

    [Fact]
    public async Task InferenceDisabledRejectsTheSearchWithoutAccessingKnowledgeStorage()
    {
        // Arrange
        using var host = new RetrievalTestHost(embeddingsEnabled: false);
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);

        // Act
        var search = () => host.SearchAsync(organization, "Where is the handbook?");

        // Assert
        var exception = await AssertWithMessageAsync("Retrieval must reject the search when embedding inference is disabled.",
            () => Assert.ThrowsAsync<InvalidOperationException>(search));

        AssertWithMessage("The search failure must explain that embedding inference is disabled.", () => Assert.Equal("Embedding inference is disabled.", exception.Message));
        AssertWithMessage("Disabled inference must prevent reads from the Knowledge database.", () => Assert.Equal(0, host.KnowledgeQueries));
    }

    [Fact]
    public async Task AFullDeploymentRateBudgetPreventsInference()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        host.Embeddings.Options.RequestsPerMinute = 1;

        await using var db = host.Embeddings.Database.CreateContext();
        var retryAt = await host.Embeddings.Store(db).ReserveRateAsync(1, CancellationToken.None);

        Assert.False(retryAt.HasValue, $"The initial reservation must consume the available request slot. Retry time: {retryAt:O}.");

        // Act
        var search = () => host.SearchAsync(organization, "Where is the handbook?");

        // Assert
        var exception = await AssertWithMessageAsync("An exhausted deployment budget must reject the inference attempt.", () => Assert.ThrowsAsync<EmbeddingException>(search));
        
        AssertWithMessage("The embedding exception must identify deployment rate limiting.", () => Assert.Equal("embedding_deployment_rate_limited", exception.ErrorCode));
        Assert.True(exception.Transient, "Deployment rate limiting must be marked retryable.");
        Assert.True(exception.RetryAfter > TimeSpan.Zero, "A rate-limited caller must receive a positive retry delay.");
        AssertWithMessage("A rate-limited question must not reach the embedding provider.", () => Assert.Empty(host.QuestionProvider.Inputs));
    }

    [Fact]
    public async Task AProviderVectorWithTheWrongDimensionsIsRejected()
    {
        // Arrange
        using var host = new RetrievalTestHost();
        var organization = await host.AddOrganizationAsync("Handbook", OrganizationRole.KnowledgeManager);
        host.QuestionProvider.Vectors = [new IndexedEmbedding(0, new float[2])];

        // Act
        var search = () => host.SearchAsync(organization, "Where is the handbook?");

        // Assert
        var exception = await AssertWithMessageAsync("A vector with unexpected dimensions must fail embedding validation.", () => Assert.ThrowsAsync<EmbeddingException>(search));
        AssertWithMessage("The embedding exception must identify the dimension mismatch.", () => Assert.Equal("invalid_response_dimensions", exception.ErrorCode));
        Assert.False(exception.Transient, "A vector dimension mismatch must be marked non-retryable.");
        AssertWithMessage("The failed vector validation must follow exactly one provider call.", () => Assert.Single(host.QuestionProvider.Inputs));
    }

    private static void AssertPreflightStopped(RetrievalTestHost host)
    {
        AssertWithMessage("A search rejected before inference must not send questions to the embedding provider.",
            () => Assert.Empty(host.QuestionProvider.Inputs));
        AssertWithMessage("A search rejected before inference must not read from the Knowledge database.",
            () => Assert.Equal(0, host.KnowledgeQueries));
    }
}
