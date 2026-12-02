using System.Text.RegularExpressions;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public sealed class EmbeddingOptions
{
    public const string SectionName = "AI:Embeddings";
    private const string DefaultModel = "text-embedding-3-small";

    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = "";
    public string DeploymentName { get; set; } = "";
    // Used to verify the actual deployed model/version through the Azure management API.
    public string ResourceId { get; set; } = "";
    public string Model { get; set; } = DefaultModel;
    public string ModelVersion { get; set; } = "1";
    public int Dimensions { get; set; } = 1536;
    public string InputFormatVersion { get; set; } = EmbeddingInputBuilder.Version;
    public int BatchSize { get; set; } = 32;
    public int MaxInputTokens { get; set; } = 8191;
    public int MaxRequestTokens { get; set; } = 100_000;
    public int RequestTimeoutSeconds { get; set; } = 90;
    public int RequestsPerMinute { get; set; } = 60;
    public int TokensPerMinute { get; set; } = 120_000;

    public string? TokenizerEncoding => Model switch
    {
        DefaultModel => "cl100k_base",
        _ => null
    };

    public bool IsValid() => !GetValidationErrors().Any();

    internal IEnumerable<string> GetValidationErrors()
    {
        if (TokenizerEncoding is null)
        {
            yield return $"{SectionName}:{nameof(Model)} must be {DefaultModel}.";
        }

        if (string.IsNullOrWhiteSpace(ModelVersion) || ModelVersion.Length > 64 || ModelVersion.Any(char.IsControl))
        {
            yield return $"{SectionName}:{nameof(ModelVersion)} requires a non-blank value of up to 64 characters without control characters.";
        }

        if (Dimensions != 1536)
        {
            yield return $"{SectionName}:{nameof(Dimensions)} must be 1536 for the current vector schema.";
        }

        if (InputFormatVersion != EmbeddingInputBuilder.Version)
        {
            yield return $"{SectionName}:{nameof(InputFormatVersion)} must be {EmbeddingInputBuilder.Version}.";
        }

        if (BatchSize is < 1 or > 32)
        {
            yield return $"{SectionName}:{nameof(BatchSize)} must be between 1 and 32.";
        }

        if (MaxInputTokens is < 1 or > 8191)
        {
            yield return $"{SectionName}:{nameof(MaxInputTokens)} must be between 1 and 8191.";
        }

        if (MaxRequestTokens < MaxInputTokens || MaxRequestTokens > 300_000)
        {
            yield return $"{SectionName}:{nameof(MaxRequestTokens)} must be at least {nameof(MaxInputTokens)} and at most 300000.";
        }

        if (RequestTimeoutSeconds is < 5 or > 240)
        {
            yield return $"{SectionName}:{nameof(RequestTimeoutSeconds)} must be between 5 and 240.";
        }

        if (RequestsPerMinute is < 1 or > 100_000)
        {
            yield return $"{SectionName}:{nameof(RequestsPerMinute)} must be between 1 and 100000.";
        }

        if (TokensPerMinute < MaxRequestTokens)
        {
            yield return $"{SectionName}:{nameof(TokensPerMinute)} must be at least {nameof(MaxRequestTokens)}.";
        }

        if (!Enabled)
        {
            yield break;
        }

        if (!IsHttpsRootEndpoint(Endpoint))
        {
            yield return $"{SectionName}:{nameof(Endpoint)} must be an HTTPS account root URL without user info, a query, or a fragment.";
        }

        if (string.IsNullOrEmpty(DeploymentName) || !Regex.IsMatch(DeploymentName, @"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{0,63}\z"))
        {
            yield return $"{SectionName}:{nameof(DeploymentName)} must be a valid Azure deployment alias of 1 to 64 characters.";
        }

        if (!IsAzureAccountResourceId(ResourceId))
        {
            yield return $"{SectionName}:{nameof(ResourceId)} must have the form " +
                "/subscriptions/<guid>/resourceGroups/<group>/providers/Microsoft.CognitiveServices/accounts/<account>.";
        }
    }

    private static bool IsHttpsRootEndpoint(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.AbsolutePath == "/" &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment);

    private static bool IsAzureAccountResourceId(string? resourceId)
    {
        if (resourceId?.Split('/') is not
            ["", var subscriptions, var subscriptionId, var resourceGroups, var resourceGroupName,
                var providers, var providerNamespace, var accounts, var accountName])
        {
            return false;
        }

        return subscriptions.Equals("subscriptions", StringComparison.OrdinalIgnoreCase) &&
            subscriptionId.Length == 36 &&
            Guid.TryParseExact(subscriptionId, "D", out _) &&
            resourceGroups.Equals("resourceGroups", StringComparison.OrdinalIgnoreCase) &&
            resourceGroupName.Length is >= 1 and <= 90 &&
            resourceGroupName[^1] != '.' &&
            resourceGroupName.All(character => char.IsLetterOrDigit(character) || character is '_' or '-' or '.' or '(' or ')') &&
            providers.Equals("providers", StringComparison.OrdinalIgnoreCase) &&
            providerNamespace.Equals("Microsoft.CognitiveServices", StringComparison.OrdinalIgnoreCase) &&
            accounts.Equals("accounts", StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(accountName, @"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{1,63}\z");
    }
}
