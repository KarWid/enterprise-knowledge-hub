using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using Microsoft.Extensions.Options;
using Microsoft.ML.Tokenizers;

namespace EnterpriseKnowledgeHub.Infrastructure.Embeddings;

internal sealed class EmbeddingTokenizer(IOptions<EmbeddingOptions> options) : IEmbeddingTokenizer
{
    private readonly TiktokenTokenizer tokenizer = TiktokenTokenizer.CreateForEncoding(
        options.Value.TokenizerEncoding ?? throw new InvalidOperationException("AI:Embeddings:Model has no supported tokenizer."));

    public int CountTokens(string input) => tokenizer.CountTokens(input);
}
