using System.ClientModel;
using System.ClientModel.Primitives;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using Microsoft.Extensions.Options;
using OpenAI.Embeddings;

namespace EnterpriseKnowledgeHub.Infrastructure.Embeddings;

internal sealed class AzureOpenAIEmbeddingProvider(
    EmbeddingClient client,
    TokenCredential credential,
    IHttpClientFactory httpClients,
    IOptions<EmbeddingOptions> options) : IEmbeddingProvider
{
    internal const string DeploymentMetadataHttpClientName = "EmbeddingDeployment";

    private const string ArmEndpoint = "https://management.azure.com";
    private const string ArmApiVersion = "2024-10-01";
    private bool accountEndpointVerified;

    public async Task ValidateDeploymentAsync(CancellationToken ct)
    {
        try
        {
            var token = await credential.GetTokenAsync(new TokenRequestContext([$"{ArmEndpoint}/.default"]), ct);
            var armClient = httpClients.CreateClient(DeploymentMetadataHttpClientName);

            // The worker checks readiness before starting its parallel slots.
            // The configured inference client and account settings stay fixed for this app instance.
            if (!accountEndpointVerified)
            {
                await VerifyAccountEndpointAsync(armClient, token.Token, ct);
                accountEndpointVerified = true;
            }

            await ValidateDeploymentMetadataAsync(armClient, token.Token, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EmbeddingDeploymentException("embedding_metadata_timeout", true);
        }
        catch (AuthenticationFailedException)
        {
            throw new EmbeddingDeploymentException("provider_identity_unavailable_check_credentials", false);
        }
        catch (HttpRequestException)
        {
            throw new EmbeddingDeploymentException("deployment_metadata_network_failure", true);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new EmbeddingDeploymentException("invalid_embedding_metadata", false)
            {
                DiagnosticDetail = "Azure returned unexpected account or deployment metadata."
            };
        }
    }

    private async Task VerifyAccountEndpointAsync(HttpClient armClient, string accessToken, CancellationToken ct)
    {
        using var json = await ReadArmMetadataAsync(armClient, options.Value.ResourceId, accessToken, "account", ct);
        var properties = json.RootElement.GetProperty("properties");
        if (!properties.TryGetProperty("endpoint", out var endpoint) ||
            endpoint.ValueKind != JsonValueKind.String ||
            !Uri.TryCreate(endpoint.GetString(), UriKind.Absolute, out var accountEndpoint) ||
            accountEndpoint.Scheme != Uri.UriSchemeHttps ||
            accountEndpoint.AbsolutePath != "/" ||
            accountEndpoint.UserInfo.Length != 0 ||
            accountEndpoint.Query.Length != 0 ||
            accountEndpoint.Fragment.Length != 0)
        {
            throw new EmbeddingDeploymentException("invalid_embedding_account_endpoint", false)
            {
                DiagnosticDetail = "Azure account metadata must provide an HTTPS root endpoint."
            };
        }

        // Compare normalized URIs so a trailing slash or different hostname casing still matches.
        var configuredEndpoint = new Uri(options.Value.Endpoint);
        if (configuredEndpoint != accountEndpoint)
        {
            throw new EmbeddingDeploymentException("embedding_endpoint_mismatch", false)
            {
                DiagnosticDetail =
                    $"The configured endpoint is {configuredEndpoint.Authority}. The Azure account endpoint is {accountEndpoint.Authority}."
            };
        }
    }

    private async Task ValidateDeploymentMetadataAsync(HttpClient armClient, string accessToken, CancellationToken ct)
    {
        // ARM metadata gives the worker the actual model version behind the deployment alias.
        // A pinned version keeps vectors consistent with the profile used to store them.
        var deploymentName = Uri.EscapeDataString(options.Value.DeploymentName);
        var deploymentResourceId = $"{options.Value.ResourceId}/deployments/{deploymentName}";
        using var json = await ReadArmMetadataAsync(armClient, deploymentResourceId, accessToken, "deployment", ct);

        var properties = json.RootElement.GetProperty("properties");
        var provisioningState = properties.GetProperty("provisioningState").GetString();
        if (provisioningState != "Succeeded")
        {
            var isTransient = provisioningState is "Accepted" or "Creating" or "Moving" or "Updating";
            throw new EmbeddingDeploymentException("embedding_deployment_not_ready", isTransient)
            {
                DiagnosticDetail = $"Azure provisioning state is {provisioningState ?? "(missing)"}."
            };
        }

        var model = properties.GetProperty("model");
        var modelFormat = model.GetProperty("format").GetString();
        var modelName = model.GetProperty("name").GetString();
        var modelVersion = model.GetProperty("version").GetString();
        var upgradePolicy = properties.TryGetProperty("versionUpgradeOption", out var upgrade) ? upgrade.GetString() : null;
        if (modelFormat != "OpenAI" ||
            modelName != options.Value.Model ||
            modelVersion != options.Value.ModelVersion ||
            upgradePolicy != "NoAutoUpgrade")
        {
            throw new EmbeddingDeploymentException("deployment_model_version_mismatch_or_not_pinned", false)
            {
                DiagnosticDetail =
                    $"Azure reported model {modelName} version {modelVersion}, format {modelFormat}, upgrade policy {upgradePolicy ?? "(missing)"}."
            };
        }
    }

    private static async Task<JsonDocument> ReadArmMetadataAsync(
        HttpClient armClient,
        string resourceId,
        string accessToken,
        string resourceKind,
        CancellationToken ct)
    {
        var metadataUri = $"{ArmEndpoint}{resourceId}?api-version={ArmApiVersion}";
        using var request = new HttpRequestMessage(HttpMethod.Get, metadataUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await armClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            var errorCode = status switch
            {
                401 or 403 => "embedding_metadata_access_denied",
                404 => "embedding_metadata_not_found",
                408 => "embedding_metadata_timeout",
                429 => "embedding_metadata_rate_limited",
                _ => "embedding_metadata_http_failure"
            };

            throw new EmbeddingDeploymentException(errorCode, status is 408 or 429 or >= 500, GetRetryDelay(response.Headers.RetryAfter))
            {
                HttpStatusCode = status,
                DiagnosticDetail = $"Could not read Azure {resourceKind} metadata."
            };
        }

        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
    }

    public async Task<EmbeddingBatchResult> GenerateAsync(IReadOnlyList<string> inputs, CancellationToken ct)
    {
        try
        {
            // Azure routes this inference request by deployment name.
            using var content = BinaryContent.Create(BinaryData.FromObjectAsJson(new
            {
                input = inputs,
                model = options.Value.DeploymentName,
                dimensions = options.Value.Dimensions,
                encoding_format = "float"
            }));

            var result = await client.GenerateEmbeddingsAsync(content, new RequestOptions { CancellationToken = ct });

            using var response = result.GetRawResponse();

            return ReadBatchResult(response, inputs.Count);
        }
        catch (ClientResultException ex)
        {
            var retryDelay = ReadRetryDelay(ex.GetRawResponse());
            var errorCode = ex.Status switch
            {
                400 => "provider_invalid_input",
                401 or 403 => "provider_identity_denied",
                404 => "provider_deployment_not_found",
                429 => "provider_rate_limited",
                _ => "provider_http_failure"
            };

            // The worker decides whether and when to retry using this classification and Azure's delay.
            var isTransient = ex.Status is 0 or 408 or 429 or >= 500;

            throw new EmbeddingException(errorCode, isTransient, retryDelay);
        }
        catch (HttpRequestException)
        {
            throw new EmbeddingException("provider_network_failure", true);
        }
        catch (AuthenticationFailedException)
        {
            throw new EmbeddingException("provider_identity_unavailable_check_credentials", false);
        }
        catch (JsonException)
        {
            throw new EmbeddingException("provider_response_not_json", false);
        }
    }

    private EmbeddingBatchResult ReadBatchResult(PipelineResponse response, int expectedCount)
    {
        using var json = JsonDocument.Parse(response.Content);
        
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new EmbeddingException("provider_response_not_object", false);
        }

        // Read usage before the vectors so the processor can record it even if the batch is unusable.
        var inputTokens = ReadInputTokens(root);
        if (!response.Headers.TryGetValue("x-request-id", out var requestId))
        {
            response.Headers.TryGetValue("apim-request-id", out requestId);
        }

        try
        {
            var data = root.GetProperty("data");
            if (data.GetArrayLength() != expectedCount)
            {
                return new EmbeddingBatchResult([], inputTokens, requestId, "invalid_response_count");
            }

            var expectedDimensions = options.Value.Dimensions;
            var vectors = new List<IndexedEmbedding>(expectedCount);
            
            foreach (var item in data.EnumerateArray())
            {
                var values = item.GetProperty("embedding");
                if (values.GetArrayLength() != expectedDimensions)
                {
                    return new EmbeddingBatchResult([], inputTokens, requestId, "invalid_response_dimensions");
                }

                var vector = new float[expectedDimensions];
                var position = 0;
                foreach (var value in values.EnumerateArray())
                {
                    vector[position++] = value.GetSingle();
                }

                // Keep Azure's response index so the store can match the vector to its input.
                var inputIndex = item.GetProperty("index").GetInt32();
                vectors.Add(new IndexedEmbedding(inputIndex, vector));
            }

            return new EmbeddingBatchResult(vectors, inputTokens, requestId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return new EmbeddingBatchResult([], inputTokens, requestId, "invalid_provider_response");
        }
    }

    private static long? ReadInputTokens(JsonElement response)
    {
        if (response.TryGetProperty("usage", out var usage) &&
            usage.ValueKind == JsonValueKind.Object &&
            usage.TryGetProperty("prompt_tokens", out var inputTokens) &&
            inputTokens.ValueKind == JsonValueKind.Number &&
            inputTokens.TryGetInt64(out var count) &&
            count >= 0)
        {
            return count;
        }

        return null;
    }

    private static TimeSpan? ReadRetryDelay(PipelineResponse? response)
    {
        // Prefer the Azure millisecond header when both retry headers are present.
        if (response?.Headers.TryGetValue("retry-after-ms", out var milliseconds) == true &&
            double.TryParse(milliseconds, CultureInfo.InvariantCulture, out var delayMilliseconds))
        {
            return TimeSpan.FromMilliseconds(Math.Clamp(delayMilliseconds, 0, 86400000));
        }

        if (response?.Headers.TryGetValue("Retry-After", out var header) == true &&
            RetryConditionHeaderValue.TryParse(header, out var parsed))
        {
            return GetRetryDelay(parsed);
        }

        return null;
    }

    private static TimeSpan? GetRetryDelay(RetryConditionHeaderValue? value) => value?.Delta ??
        (value?.Date is { } date ? TimeSpan.FromSeconds(Math.Max(0, (date - DateTimeOffset.UtcNow).TotalSeconds)) : null);
}
