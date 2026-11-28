using System.Security.Cryptography;
using System.Text;
using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public sealed class EmbeddingProfile
{
    public string Id { get; private set; } = "";
    public string Provider { get; private set; } = "AzureOpenAI";
    public string Model { get; private set; } = "";
    public string ModelVersion { get; private set; } = "";
    public int Dimensions { get; private set; }
    public string InputFormatVersion { get; private set; } = "";

    private EmbeddingProfile() { }

    public static EmbeddingProfile Create(EmbeddingOptions options)
    {
        if (!options.IsValid())
        {
            throw new InvalidOperationException("Invalid embedding configuration.");
        }

        var definition = $"AzureOpenAI\n{options.Model}\n{options.ModelVersion}\n{options.Dimensions}\n{options.InputFormatVersion}";
        
        return new EmbeddingProfile
        {
            Id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(definition))),
            Model = options.Model,
            ModelVersion = options.ModelVersion,
            Dimensions = options.Dimensions,
            InputFormatVersion = options.InputFormatVersion
        };
    }
}
