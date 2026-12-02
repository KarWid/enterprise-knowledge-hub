using System.ClientModel.Primitives;
using System.Net;
using System.Text;
using System.Text.Json;
using Azure.AI.OpenAI;
using Azure.Core;
using EnterpriseKnowledgeHub.Infrastructure.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using Microsoft.Extensions.Options;
using Xunit.Sdk;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class AzureEmbeddingAdapterTests
{
    private const string ResourceId =
        "/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test";
    private const string DeploymentPath = ResourceId + "/deployments/embedding-alias";

    [Fact]
    public async Task SdkAdapter_ReturnsIndexedVectorsAndProviderUsage_UsingEntraBearerAuthentication()
    {
        // Arrange
        string? authorization = null;
        string? path = null;
        using var http = new HttpClient(new Handler(request =>
        {
            authorization = request.Headers.Authorization?.ToString();
            path = request.RequestUri!.AbsolutePath;
            // The adapter should preserve the provider's indexes even when results arrive out of order.
            var response = Json(new
            {
                @object = "list",
                model = "text-embedding-3-small",
                data = new[]
                {
                    new { @object = "embedding", index = 1, embedding = Enumerable.Repeat(2f, 1536).ToArray() },
                    new { @object = "embedding", index = 0, embedding = Enumerable.Repeat(4f, 1536).ToArray() }
                },
                usage = new { prompt_tokens = 37, total_tokens = 37 }
            });
            // Azure returns its request ID in a response header, separate from the vector data.
            response.Headers.Add("apim-request-id", "azure-request");
            return response;
        }));
        var provider = Create(http);

        // Act
        var batch = await provider.GenerateAsync(["first", "second"], default);

        // Assert
        AssertWithMessage("The embedding request should use the Entra bearer token.", () => Assert.Equal("Bearer test-entra-token", authorization));
        AssertWithMessage("The SDK should address the embedding deployment by its configured alias.", () => Assert.Contains("embedding-alias", path));
        AssertWithMessage("The adapter should preserve the response indexes in provider order.", () => Assert.Equal([1, 0], batch.Vectors.Select(x => x.Index)));
        AssertWithMessage("The first vector should retain the value returned for index one.", () => Assert.Equal(2f, batch.Vectors[0].Vector.Span[0]));
        AssertWithMessage("Input usage should come from the provider's prompt token count.", () => Assert.Equal(37L, batch.InputTokens));
        AssertWithMessage("The adapter should expose Azure's request ID for correlation.", () => Assert.Equal("azure-request", batch.ProviderRequestId));
    }

    [Fact]
    public async Task MalformedVectorPreservesReportedTokens()
    {
        // Arrange
        using var http = new HttpClient(new Handler(_ => Json(new
        {
            // Break the vector payload while leaving the provider's usage intact.
            data = new[] { new { index = 0, embedding = "malformed vector" } },
            usage = new { prompt_tokens = 17 }
        })));

        // Act
        var batch = await Create(http).GenerateAsync(["text"], default);

        // Assert
        AssertWithMessage("A non-array embedding should be reported as an invalid provider response.", () => Assert.Equal("invalid_provider_response", batch.ValidationError));
        AssertWithMessage("A malformed vector should leave the batch without usable vectors.", () => Assert.Empty(batch.Vectors));
        AssertWithMessage("The reported token count should survive vector validation failure.", () => Assert.Equal(17L, batch.InputTokens));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData(-1)]
    public async Task MissingOrInvalidProviderUsageRemainsUnknown(object? promptTokens)
    {
        // Arrange
        using var http = new HttpClient(new Handler(_ => Json(new
        {
            data = new[] { new { index = 0, embedding = new float[1536] } },
            // Keep the vector valid so each case isolates how the adapter interprets usage.
            usage = promptTokens is null ? null : new { prompt_tokens = promptTokens }
        })));

        // Act
        var batch = await Create(http).GenerateAsync(["text"], default);

        // Assert
        AssertWithMessage("A valid vector should remain available when usage is missing or invalid.", () => Assert.Single(batch.Vectors));
        AssertWithMessage("Missing or invalid usage should leave the input token count unknown.", () => Assert.Null(batch.InputTokens));
    }

    [Fact]
    public async Task AdapterDoesNotMultiplyRetriesAndPreservesRetryAfter()
    {
        // Arrange
        var calls = 0;
        using var http = new HttpClient(new Handler(_ =>
        {
            calls++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent(
                    """{"error":{"code":"rate_limit","message":"test"}}""",
                    Encoding.UTF8,
                    "application/json")
            };
            // Tell the worker how long to wait before its next attempt.
            response.Headers.Add("Retry-After", "120");
            return response;
        }));

        var provider = Create(http);

        // Act
        var error = await AssertWithMessageAsync("A rate-limited embedding request should throw an embedding exception.",
            () => Assert.ThrowsAsync<EmbeddingException>(() => provider.GenerateAsync(["text"], default)));

        // Assert
        Assert.True(error.Transient, "An HTTP 429 should be classified as transient.");
        AssertWithMessage("The exception should carry Azure's 120-second Retry-After value.",() => Assert.Equal(TimeSpan.FromSeconds(120), error.RetryAfter));
        AssertWithMessage("The adapter should make one HTTP attempt and leave retries to the worker.",() => Assert.Equal(1, calls));
    }

    [Theory]
    [InlineData("1", "NoAutoUpgrade", true)]
    [InlineData("2", "NoAutoUpgrade", false)]
    [InlineData("1", "OnceNewDefaultVersionAvailable", false)]
    public async Task ActualDeploymentVersionMustMatchProfileAndBePinned(string version, string upgrade, bool valid)
    {
        // Arrange
        using var http = new HttpClient(new Handler(request => request.RequestUri!.AbsolutePath == ResourceId
            ? AccountMetadata()
            : DeploymentMetadata(version, upgrade)));
        var provider = Create(http);

        // A deployment is ready only when it matches the profile and automatic upgrades are disabled.
        if (valid)
        {
            await provider.ValidateDeploymentAsync(default);
            return;
        }

        var error = await AssertWithMessageAsync("Readiness should reject an unexpected version or automatic upgrade policy.",
            () => Assert.ThrowsAsync<EmbeddingDeploymentException>(() => provider.ValidateDeploymentAsync(default)));
        
        Assert.False(error.Transient, "A deployment that can drift from the configured profile should require operator action.");
        AssertWithMessage("The diagnostic should include the model version reported by Azure.", () => Assert.Contains($"version {version}", error.DiagnosticDetail));
        AssertWithMessage("The diagnostic should include the upgrade policy reported by Azure.", () => Assert.Contains($"upgrade policy {upgrade}", error.DiagnosticDetail));
    }

    [Theory]
    [InlineData("https://other.openai.azure.com/")]
    [InlineData("https://test.openai.azure.com:8443/")]
    public async Task ReadinessRejectsMismatchedEndpointAndCachesSuccessfulAccountCheck(string mismatchedEndpoint)
    {
        // Arrange
        var accountEndpoint = mismatchedEndpoint;
        var accountReads = 0;
        var deploymentReads = 0;
        using var http = new HttpClient(new Handler(request =>
        {
            // The fake handles both ARM reads and checks the request before returning metadata.
            var uri = request.RequestUri!;
            AssertWithMessage("The metadata request should go to Azure Resource Manager.", () => Assert.Equal("management.azure.com", uri.Host));
            AssertWithMessage("The metadata request should use the expected ARM API version.", () => Assert.Equal("?api-version=2024-10-01", uri.Query));
            AssertWithMessage("The metadata request should read Azure configuration using GET.", () => Assert.Equal(HttpMethod.Get, request.Method));
            AssertWithMessage("The ARM request should use the Entra bearer token.", () => Assert.Equal("Bearer test-entra-token", request.Headers.Authorization?.ToString()));
            if (uri.AbsolutePath == ResourceId)
            {
                accountReads++;
                return AccountMetadata(accountEndpoint);
            }

            AssertWithMessage("The deployment metadata request should target the configured account and alias.",
                () => Assert.Equal(DeploymentPath, uri.AbsolutePath));
            deploymentReads++;
            return DeploymentMetadata();
        }));

        var provider = Create(http);

        // Act with the mismatched endpoint.
        var error = await AssertWithMessageAsync("Readiness should reject the mismatched endpoint before reading deployment metadata.",
            () => Assert.ThrowsAsync<EmbeddingDeploymentException>(() => provider.ValidateDeploymentAsync(default)));

        // Assert that deployment metadata was never requested.
        AssertWithMessage("The readiness failure should identify the endpoint mismatch.", () => Assert.Equal("embedding_endpoint_mismatch", error.ErrorCode));
        Assert.False(error.Transient, "A mismatched endpoint should require a configuration change.");
        
        AssertWithMessage("The diagnostic should show the authority returned by ARM.", () => Assert.Contains(new Uri(mismatchedEndpoint).Authority, error.DiagnosticDetail));
        AssertWithMessage("The initial readiness check should look up the account once.", () => Assert.Equal(1, accountReads));
        AssertWithMessage("The adapter should stop before reading deployment metadata for a mismatched account.", () => Assert.Equal(0, deploymentReads));

        // Act again with the expected endpoint.
        // The corrected endpoint matches the configured endpoint after normalizing casing and the trailing slash.
        accountEndpoint = "https://TEST.openai.azure.com/";
        await provider.ValidateDeploymentAsync(default);
        await provider.ValidateDeploymentAsync(default);

        // Assert that a successful account check is cached while deployment metadata is checked each time.
        AssertWithMessage("The successful account lookup should be reused on the next readiness check.", () => Assert.Equal(2, accountReads));
        AssertWithMessage("Each successful readiness check should read the deployment metadata.", () => Assert.Equal(2, deploymentReads));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "embedding_metadata_access_denied", false)]
    [InlineData(HttpStatusCode.NotFound, "embedding_metadata_not_found", false)]
    [InlineData(HttpStatusCode.TooManyRequests, "embedding_metadata_rate_limited", true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "embedding_metadata_http_failure", true)]
    public async Task ReadinessReportsArmHttpFailure(HttpStatusCode status, string errorCode, bool transient)
    {
        // Arrange
        // Return valid account metadata so the failure comes from the deployment read.
        using var http = new HttpClient(new Handler(request => request.RequestUri!.AbsolutePath == ResourceId
            ? AccountMetadata()
            : new HttpResponseMessage(status)));

        // Act
        var error = await AssertWithMessageAsync("An unsuccessful ARM response should surface as a deployment exception.",
            () => Assert.ThrowsAsync<EmbeddingDeploymentException>(() => Create(http).ValidateDeploymentAsync(default)));

        // Assert
        AssertWithMessage("The deployment exception should use the error code for the ARM status.", () => Assert.Equal(errorCode, error.ErrorCode));
        AssertWithMessage("The retry classification should reflect the ARM failure type.", () => Assert.Equal(transient, error.Transient));
        AssertWithMessage("The deployment exception should retain the ARM HTTP status.", () => Assert.Equal((int)status, error.HttpStatusCode));
        AssertWithMessage("The diagnostic should explain which metadata operation failed.", () => Assert.Equal("Could not read Azure deployment metadata.", error.DiagnosticDetail));
    }

    [Theory]
    [InlineData("Creating", true)]
    [InlineData("Failed", false)]
    public async Task ReadinessReportsDeploymentProvisioningState(string state, bool transient)
    {
        // Arrange
        // Keep the model and version valid so the provisioning state determines readiness.
        using var http = new HttpClient(new Handler(request => request.RequestUri!.AbsolutePath == ResourceId
            ? AccountMetadata()
            : DeploymentMetadata(provisioningState: state)));

        // Act
        var error = await AssertWithMessageAsync("A deployment that is still provisioning or failed should be rejected.",
            () => Assert.ThrowsAsync<EmbeddingDeploymentException>(() => Create(http).ValidateDeploymentAsync(default)));

        // Assert
        AssertWithMessage("The deployment exception should identify the deployment as not ready.", () => Assert.Equal("embedding_deployment_not_ready", error.ErrorCode));
        AssertWithMessage("Creating should be retryable and Failed should require intervention.", () => Assert.Equal(transient, error.Transient));
        AssertWithMessage("The diagnostic should include the provisioning state returned by ARM.", () => Assert.Contains(state, error.DiagnosticDetail));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadinessDistinguishesMetadataTimeoutFromCallerCancellation(bool cancelCaller)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new Handler(_ =>
        {
            if (cancelCaller)
            {
                cancellation.Cancel();
            }

            // The same transport exception represents a timeout when the caller's token is still active.
            throw new OperationCanceledException();
        }));

        var provider = Create(http);

        // Act and assert
        if (cancelCaller)
        {
            await AssertWithMessageAsync("Caller cancellation should propagate as cancellation.",
                () => Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.ValidateDeploymentAsync(cancellation.Token)));
            return;
        }

        var error = await AssertWithMessageAsync("A cancelled metadata request with an active caller should surface as a deployment timeout.",
            () => Assert.ThrowsAsync<EmbeddingDeploymentException>(() => provider.ValidateDeploymentAsync(cancellation.Token)));

        AssertWithMessage("The deployment exception should identify a metadata timeout.", () => Assert.Equal("embedding_metadata_timeout", error.ErrorCode));
        Assert.True(error.Transient, "A metadata timeout should be safe to retry.");
    }

    // Keep xUnit's expected and actual output alongside the reason for the assertion.
    private static void AssertWithMessage(string message, Action assertion)
    {
        try
        {
            assertion();
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{message}{Environment.NewLine}{exception.Message}", exception);
        }
    }

    private static async Task<T> AssertWithMessageAsync<T>(string message, Func<Task<T>> assertion)
    {
        try
        {
            return await assertion();
        }
        catch (XunitException exception)
        {
            throw new XunitException($"{message}{Environment.NewLine}{exception.Message}", exception);
        }
    }

    private static AzureOpenAIEmbeddingProvider Create(HttpClient http)
    {
        // Use the real SDK with a fake transport and credential so the test can inspect outbound requests.
        var credential = new Credential();
        var client = new AzureOpenAIClient(
            new Uri("https://test.openai.azure.com"),
            credential,
            new AzureOpenAIClientOptions
            {
                Transport = new HttpClientPipelineTransport(http),
                RetryPolicy = new ClientRetryPolicy(0)
            });
        var options = new EmbeddingOptions
        {
            Enabled = true,
            Endpoint = "https://test.openai.azure.com",
            DeploymentName = "embedding-alias",
            ResourceId = ResourceId
        };

        return new AzureOpenAIEmbeddingProvider(
            client.GetEmbeddingClient(options.DeploymentName),
            credential,
            new Factory(http),
            Options.Create(options));
    }

    private static HttpResponseMessage AccountMetadata(string endpoint = "https://test.openai.azure.com/") =>
        Json(new { properties = new { endpoint } });

    private static HttpResponseMessage DeploymentMetadata(
        string version = "1", string upgrade = "NoAutoUpgrade", string provisioningState = "Succeeded") =>
        Json(new
        {
            properties = new
            {
                model = new { format = "OpenAI", name = "text-embedding-3-small", version },
                provisioningState,
                versionUpgradeOption = upgrade
            }
        });

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
    };
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }

    private sealed class Factory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class Credential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken ct) =>
            new("test-entra-token", DateTimeOffset.UtcNow.AddHours(1));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken ct) =>
            ValueTask.FromResult(GetToken(requestContext, ct));
    }
}
