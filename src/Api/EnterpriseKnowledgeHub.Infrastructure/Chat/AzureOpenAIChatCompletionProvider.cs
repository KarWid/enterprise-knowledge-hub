using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed class AzureOpenAIChatCompletionProvider(
    IHttpClientFactory httpClientFactory,
    TokenCredential credential,
    IOptions<ChatDeploymentOptions> chatOptions,
    IOptions<EmbeddingOptions> embeddingOptions) : IChatCompletionProvider
{
    internal const string HttpClientName = "AzureOpenAIChat";
    private static readonly TokenRequestContext TokenContext = new(["https://cognitiveservices.azure.com/.default"]);

    public bool IsConfigured => embeddingOptions.Value.Enabled && !string.IsNullOrWhiteSpace(chatOptions.Value.DeploymentName);

    public Task<TResponse?> CompleteAsync<TResponse>(
        string systemInstruction,
        string question,
        IReadOnlyList<ChatSource> sources,
        IChatResponseSchema<TResponse> responseSchema,
        CancellationToken cancellationToken) where TResponse : class =>
            CompleteCoreAsync(
                systemInstruction, 
                new ChatUserInput(question, sources), 
                responseSchema,
                recordUsageAsync: null, 
                cancellationToken);

    public Task<TResponse?> CompleteWithUsageAsync<TResponse>(
        string systemInstruction,
        string question,
        IReadOnlyList<ChatSource> sources,
        IChatResponseSchema<TResponse> responseSchema,
        IReadOnlyList<ChatHistoryTurn> history,
        Func<ChatTokenUsage, Task> recordUsageAsync,
        CancellationToken cancellationToken,
        string? resolvedQuestion = null) where TResponse : class =>
            CompleteCoreAsync(
                systemInstruction,
                new ChatUserInput(
                    question, 
                    sources, 
                    history.Count == 0 ? null : history, 
                    resolvedQuestion),
                responseSchema, 
                recordUsageAsync, 
                cancellationToken);

    private async Task<TResponse?> CompleteCoreAsync<TResponse>(
        string systemInstruction,
        ChatUserInput input,
        IChatResponseSchema<TResponse> responseSchema,
        Func<ChatTokenUsage, Task>? recordUsageAsync,
        CancellationToken cancellationToken) where TResponse : class
    {
        var completion = await RequestCompletionAsync(systemInstruction, input, responseSchema, cancellationToken);
        
        if (recordUsageAsync is not null && completion?.Usage is { ValueKind: JsonValueKind.Object } usage)
        {
            var inputTokens = ReadTokenCount(usage, "prompt_tokens");
            var outputTokens = ReadTokenCount(usage, "completion_tokens");
            if (inputTokens.HasValue || outputTokens.HasValue)
            {
                await recordUsageAsync(new ChatTokenUsage(inputTokens, outputTokens));
            }
        }

        return ReadContent<TResponse>(completion);
    }

    private async Task<AzureChatCompletionResponse?> RequestCompletionAsync<TResponse>(
        string systemInstruction,
        ChatUserInput input,
        IChatResponseSchema<TResponse> responseSchema,
        CancellationToken cancellationToken) where TResponse : class
    {
        if (!IsConfigured)
        {
            throw new ChatCompletionException("chat_not_configured", unavailable: true);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));

        try
        {
            using var schema = JsonDocument.Parse(responseSchema.JsonSchema);
            var endpoint = new Uri(new Uri(embeddingOptions.Value.Endpoint), "/openai/v1/chat/completions");

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Content = JsonContent.Create(new
            {
                model = chatOptions.Value.DeploymentName!.Trim(),
                messages = new[]
                {
                    new { role = "system", content = systemInstruction },
                    new { role = "user", content = JsonSerializer.Serialize(input, JsonSerializerOptions.Web) }
                },
                max_completion_tokens = chatOptions.Value.MaxOutputTokenCount,
                response_format = new
                {
                    type = "json_schema",
                    json_schema = new { name = responseSchema.Name, strict = true, schema = schema.RootElement }
                }
            });

            var token = await credential.GetTokenAsync(TokenContext, timeout.Token);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

            using var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<AzureChatCompletionResponse>(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChatCompletionException("chat_provider_timeout", unavailable: true);
        }
        catch (HttpRequestException exception)
        {
            // Provider errors can contain submitted content. Surface only a stable application error.
            var statusCode = (int?)exception.StatusCode;
            throw new ChatCompletionException("chat_provider_failure", unavailable: statusCode is null or 408 or 429 or >= 500);
        }
        catch (AuthenticationFailedException)
        {
            throw new ChatCompletionException("chat_provider_authentication_failed", unavailable: true);
        }
        catch (JsonException)
        {
            throw new ChatCompletionException("chat_invalid_response");
        }
    }

    private static long? ReadTokenCount(JsonElement usage, string propertyName)
    {
        if (!usage.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (!value.TryGetInt64(out var count) || count < 0)
        {
            return null;
        }

        return count;
    }

    private static TResponse? ReadContent<TResponse>(AzureChatCompletionResponse? completion) where TResponse : class
    {
        try
        {
            // Validate the single expected choice after the optional usage callback.
            if (completion?.Choices is not { ValueKind: JsonValueKind.Array } choices
                || choices.Deserialize<AzureChatCompletionChoice?[]>(JsonSerializerOptions.Web) is not [{ } choice])
            {
                throw new ChatCompletionException("chat_invalid_response");
            }

            // Azure can return a refusal or filter the output without usable response content.
            if (choice.FinishReason == "content_filter" || !string.IsNullOrWhiteSpace(choice.Message?.Refusal))
            {
                return null;
            }

            // A normal stop and nonempty content are required for structured output.
            if (choice.FinishReason != "stop" || string.IsNullOrWhiteSpace(choice.Message?.Content))
            {
                throw new ChatCompletionException("chat_invalid_response");
            }

            // Azure wraps the JSON produced by the model in the message's content string.
            return JsonSerializer.Deserialize<TResponse>(choice.Message.Content, JsonSerializerOptions.Web)
                ?? throw new ChatCompletionException("chat_invalid_response");
        }
        catch (JsonException)
        {
            throw new ChatCompletionException("chat_invalid_response");
        }
    }
}
