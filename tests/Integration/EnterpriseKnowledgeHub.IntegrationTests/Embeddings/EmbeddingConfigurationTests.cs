using System.Security.Cryptography;
using System.Text;
using Azure.Core;
using Azure.Identity;
using EnterpriseKnowledgeHub.Infrastructure;
using EnterpriseKnowledgeHub.Infrastructure.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using EnterpriseKnowledgeHub.Modules.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenAI.Embeddings;

namespace EnterpriseKnowledgeHub.IntegrationTests.Embeddings;

public sealed class EmbeddingConfigurationTests
{
    [Theory]
    [InlineData("AI:Embeddings:Dimensions", "3072")]
    [InlineData("AI:Embeddings:Model", "text-embedding-3-large")]
    [InlineData("AI:Embeddings:BatchSize", "100")]
    [InlineData("AI:Embeddings:MaxRequestTokens", "8190")]
    [InlineData("AI:Embeddings:Endpoint", "https://test.openai.azure.com/#fragment")]
    [InlineData("AI:Embeddings:DeploymentName", "invalid alias")]
    [InlineData("AI:Embeddings:ResourceId", "/subscriptions/------------------------------------/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test")]
    [InlineData("AI:Embeddings:ResourceId", "/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/MicrosoftXCognitiveServices/accounts/test")]
    [InlineData("AI:Embeddings:ResourceId", "/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test/deployments/alias")]
    public void BoundOptionsRejectInvalidConfigurationAtStartup(string key, string value)
    {
        // Arrange
        var settings = EnabledEmbeddingSettings();
        settings[key] = value;

        using var services = CreateServices(settings);

        // Act
        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        Assert.Equal(typeof(EmbeddingOptions), error.OptionsType);
        Assert.Contains(error.Failures, failure => failure.StartsWith(key + " ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test")]
    [InlineData("/SUBSCRIPTIONS/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourcegroups/test.group(prod)/PROVIDERS/microsoft.cognitiveservices/ACCOUNTS/test")]
    public void EnabledEmbeddingSettingsAcceptValidAccountResourceIds(string resourceId)
    {
        // Arrange
        var settings = EnabledEmbeddingSettings();
        settings["AI:Embeddings:ResourceId"] = resourceId;

        using var services = CreateServices(settings);

        // Act and assert that startup validation succeeds.
        services.GetRequiredService<IStartupValidator>().Validate();
    }

    [Fact]
    public void StartupReportsEachMissingAzureSettingWhenEmbeddingsAreEnabled()
    {
        // Arrange
        using var services = CreateServices(new() { ["AI:Embeddings:Enabled"] = "true" });

        // Act
        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        Assert.Contains("AI:Embeddings:Endpoint", error.Message);
        Assert.Contains("AI:Embeddings:DeploymentName", error.Message);
        Assert.Contains("AI:Embeddings:ResourceId", error.Message);
    }

    [Fact]
    public void ConfiguredModelSelectsCl100kTokenizerRegardlessOfDeploymentAlias()
    {
        // Arrange
        using var services = CreateServices(new()
        {
            ["AI:Embeddings:Model"] = "text-embedding-3-small",
            ["AI:Embeddings:DeploymentName"] = "custom-alias"
        });
        
        services.GetRequiredService<IStartupValidator>().Validate();

        // Act
        var options = services.GetRequiredService<IOptions<EmbeddingOptions>>().Value;
        var tokenizer = services.GetRequiredService<IEmbeddingTokenizer>();
        var tokenCount = tokenizer.CountTokens("お誕生日おめでとう");

        // Assert
        Assert.Equal("cl100k_base", options.TokenizerEncoding);
        Assert.Equal(9, tokenCount);
    }

    [Fact]
    public void EnabledEmbeddingsResolveAndReuseAzureServicesAcrossScopes()
    {
        // Arrange
        using var services = CreateServices(EnabledEmbeddingSettings());
        services.GetRequiredService<IStartupValidator>().Validate();

        using var firstScope = services.CreateScope();
        using var secondScope = services.CreateScope();

        // Act
        var first = firstScope.ServiceProvider;
        var second = secondScope.ServiceProvider;

        var credential = first.GetRequiredService<TokenCredential>();
        var embeddingClient = first.GetRequiredService<EmbeddingClient>();
        var provider = first.GetRequiredService<IEmbeddingProvider>();
        using var metadataClient = first.GetRequiredService<IHttpClientFactory>()
            .CreateClient(AzureOpenAIEmbeddingProvider.DeploymentMetadataHttpClientName);

        // Assert
        Assert.IsType<DefaultAzureCredential>(credential);
        Assert.Same(credential, second.GetRequiredService<TokenCredential>());
        Assert.Same(embeddingClient, second.GetRequiredService<EmbeddingClient>());
        Assert.IsType<AzureOpenAIEmbeddingProvider>(provider);
        Assert.Same(provider, second.GetRequiredService<IEmbeddingProvider>());
        Assert.Equal(TimeSpan.FromSeconds(30), metadataClient.Timeout);
    }

    [Fact]
    public void InputIncludesContext_HashesExactUtf8_AndDoesNotAlterSource()
    {
        // Arrange
        var tokenizer = new EmbeddingTokenizer(Options.Create(new EmbeddingOptions()));
        var builder = new EmbeddingInputBuilder(tokenizer);
        const string source = "zażółć\r\n\n content ";

        // Act
        var result = builder.Build(Guid.NewGuid(), "Handbook", "People > Leave", source, 8191);

        // Assert
        Assert.Equal("Document: Handbook\nSection: People > Leave\n\n" + source, result.Text);
        var expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(result.Text)));
        Assert.Equal(expectedHash, result.Hash);
        Assert.Equal(tokenizer.CountTokens(result.Text), result.Tokens);
        Assert.EndsWith(source, result.Text);
    }

    [Fact]
    public void OversizedInput_ReportsRechunkingErrorAndNeverTruncates()
    {
        // Arrange
        var builder = new EmbeddingInputBuilder(new EmbeddingTokenizer(Options.Create(new EmbeddingOptions())));

        // Act
        var error = Assert.Throws<EmbeddingException>(() => builder.Build(Guid.NewGuid(), "Title", "Section", "text", 1));

        // Assert
        Assert.Equal("input_too_large_rechunk_with_smaller_limit", error.ErrorCode);
        Assert.False(error.Transient);
    }

    [Fact]
    public void ProfileDependsOnEmbeddingSpaceAndInputVersion_NotDeploymentAlias()
    {
        // Arrange
        var options = new EmbeddingOptions();
        var original = EmbeddingProfile.Create(options);

        // Act
        options.DeploymentName = "another-deployment";

        var renamedDeployment = EmbeddingProfile.Create(options);
        options.ModelVersion = "2";
        var newModelVersion = EmbeddingProfile.Create(options);

        // Assert
        Assert.Equal(original.Id, renamedDeployment.Id);
        Assert.NotEqual(original.Id, newModelVersion.Id);
        Assert.Equal("1", original.ModelVersion);
    }

    [Theory]
    [InlineData(1536, true)]
    [InlineData(3072, false)]
    [InlineData(0, false)]
    public void DimensionsRequireSupportedSchema(int dimensions, bool valid)
    {
        // Arrange
        var options = new EmbeddingOptions { Dimensions = dimensions };

        // Act
        var isValid = options.IsValid();

        // Assert
        Assert.Equal(valid, isValid);
    }

    [Fact]
    public void OptionsRejectMissingAzureSettingsAndUnsupportedEmbeddingProfiles()
    {
        // Arrange
        var missingAzureSettings = new EmbeddingOptions { Enabled = true };
        var unsupportedModel = new EmbeddingOptions { Model = "other-equal-dimensional-model" };
        var unsupportedInputFormat = new EmbeddingOptions { InputFormatVersion = "other" };

        // Act and assert
        Assert.False(missingAzureSettings.IsValid());
        Assert.False(unsupportedModel.IsValid());
        Assert.False(unsupportedInputFormat.IsValid());
    }

    [Fact]
    public void WorkerOptionsRejectZeroConcurrencyAndLateLeaseRenewal()
    {
        // Arrange
        var noWorkers = new DocumentEmbeddingWorkerOptions { Concurrency = 0 };
        var lateRenewal = new DocumentEmbeddingWorkerOptions { LeaseSeconds = 60, RenewalSeconds = 30 };

        // Act and assert
        Assert.False(noWorkers.IsValid());
        Assert.False(lateRenewal.IsValid());
    }

    private static Dictionary<string, string?> EnabledEmbeddingSettings() => new()
    {
        ["AI:Embeddings:Enabled"] = "true",
        ["AI:Embeddings:Endpoint"] = "https://test.openai.azure.com",
        ["AI:Embeddings:DeploymentName"] = "embedding-alias",
        ["AI:Embeddings:ResourceId"] = "/subscriptions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/resourceGroups/test/providers/Microsoft.CognitiveServices/accounts/test"
    };

    private static ServiceProvider CreateServices(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();

        services.AddKnowledgeModule(configuration, "test");
        services.AddEnterpriseKnowledgeHubInfrastructureModule(configuration);

        return services.BuildServiceProvider();
    }
}
