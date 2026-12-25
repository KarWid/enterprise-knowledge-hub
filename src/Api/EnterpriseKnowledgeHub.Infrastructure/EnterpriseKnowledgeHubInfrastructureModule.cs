using System.ClientModel.Primitives;
using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.Infrastructure.BlobStorage;
using EnterpriseKnowledgeHub.Infrastructure.Chat;
using EnterpriseKnowledgeHub.Infrastructure.Chunking;
using EnterpriseKnowledgeHub.Infrastructure.DocumentUploads;
using EnterpriseKnowledgeHub.Infrastructure.DocumentUploads.Validation;
using EnterpriseKnowledgeHub.Infrastructure.Email;
using EnterpriseKnowledgeHub.Infrastructure.Embeddings;
using EnterpriseKnowledgeHub.Infrastructure.Invitations;
using EnterpriseKnowledgeHub.Infrastructure.TextExtraction;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Chunking;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.TextExtraction;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI.Embeddings;

namespace EnterpriseKnowledgeHub.Infrastructure;

public static class EnterpriseKnowledgeHubInfrastructureModule
{
    public static IServiceCollection AddEnterpriseKnowledgeHubInfrastructureModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton<TokenCredential, DefaultAzureCredential>();
        services.AddSingleton<IEmailProvider>(serviceProvider => new SimulatedEmailProvider(
            configuration.GetValue<bool>("InvitationEmail:SimulationEnabled"),
            serviceProvider.GetRequiredService<ILogger<SimulatedEmailProvider>>()));
        services.AddSingleton<IInvitationEmailSender, InvitationEmailSender>();
        AddBlobStorage(services, configuration);

        services.AddSingleton<IDocumentContentValidator, PdfDocumentContentValidator>();
        services.AddSingleton<IDocumentContentValidator, MarkdownDocumentContentValidator>();
        services.AddSingleton<IDocumentTextExtractor, MarkdownDocumentTextExtractor>();
        services.AddSingleton<IDocumentChunker, MarkdownDocumentChunker>();
        services.AddHostedService<DocumentUploadWorker>();
        services.AddHostedService<DocumentTextExtractionWorker>();
        services.AddHostedService<DocumentChunkingWorker>();

        AddDocumentEmbeddings(services);
        AddChatCompletion(services, configuration);
        return services;
    }

    private static void AddBlobStorage(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<BlobStorageOptions>(configuration.GetSection(BlobStorageOptions.SectionName));
        services.AddSingleton<BlobServiceClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
            if (!Uri.TryCreate(options.AccountUrl, UriKind.Absolute, out var accountUri) ||
                accountUri.Scheme != Uri.UriSchemeHttps ||
                !string.IsNullOrEmpty(accountUri.Query) ||
                !string.IsNullOrEmpty(accountUri.UserInfo))
            {
                throw new InvalidOperationException("BlobStorage:AccountUrl must be configured with the storage account blob endpoint.");
            }

            if (string.IsNullOrWhiteSpace(options.ContainerName))
            {
                throw new InvalidOperationException("BlobStorage:ContainerName must be configured.");
            }

            return new BlobServiceClient(
                accountUri,
                serviceProvider.GetRequiredService<TokenCredential>());
        });

        services.AddSingleton<BlobContainerClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;
            return serviceProvider.GetRequiredService<BlobServiceClient>().GetBlobContainerClient(options.ContainerName);
        });

        services.AddSingleton<IDocumentBlobStorage, AzureBlobDocumentStorage>();
    }

    private static void AddChatCompletion(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ChatDeploymentOptions>()
            .Bind(configuration.GetSection(ChatDeploymentOptions.SectionName))
            .Validate(options => options.MaxOutputTokenCount > 0, "AI:Chat:MaxOutputTokenCount must be greater than zero.")
            .ValidateOnStart();
        services.AddHttpClient(AzureOpenAIChatCompletionProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        services.AddSingleton<IChatCompletionProvider, AzureOpenAIChatCompletionProvider>();
    }

    private static void AddDocumentEmbeddings(IServiceCollection services)
    {
        services.AddHttpClient(
            AzureOpenAIEmbeddingProvider.DeploymentMetadataHttpClientName,
            client => client.Timeout = TimeSpan.FromSeconds(30));

        services.AddSingleton<EmbeddingClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<EmbeddingOptions>>().Value;
            if (!options.Enabled)
            {
                throw new InvalidOperationException("Embedding inference is disabled.");
            }

            var clientOptions = new AzureOpenAIClientOptions
            {
                // Inference callers handle retries according to their own execution model.
                RetryPolicy = new ClientRetryPolicy(0),
                NetworkTimeout = TimeSpan.FromSeconds(options.RequestTimeoutSeconds)
            };

            var client = new AzureOpenAIClient(
                new Uri(options.Endpoint),
                serviceProvider.GetRequiredService<TokenCredential>(),
                clientOptions);
                
            return client.GetEmbeddingClient(options.DeploymentName);
        });

        services.AddSingleton(sp => new Lazy<EmbeddingClient>(() => sp.GetRequiredService<EmbeddingClient>()));
        services.AddSingleton<IEmbeddingTokenizer, EmbeddingTokenizer>();
        services.AddSingleton<IEmbeddingProvider, AzureOpenAIEmbeddingProvider>();
        services.AddHostedService<DocumentEmbeddingWorker>();
    }
}
