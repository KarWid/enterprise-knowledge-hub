using System.Security.Cryptography;
using System.Text;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;

public interface IEmbeddingTokenizer
{
    int CountTokens(string input);
}

public sealed record EmbeddingInput(Guid ChunkId, string Text, string Hash, int Tokens);

public sealed class EmbeddingInputBuilder(IEmbeddingTokenizer tokenizer)
{
    // The profile includes this version so a change to the input format gets a new profile.
    public const string Version = "title-section-text-v1";

    public EmbeddingInput Build(Guid chunkId, string? title, string? sectionPath, string chunkText, int maximumTokens)
    {
        if (string.IsNullOrWhiteSpace(chunkText))
        {
            throw new EmbeddingException("empty_chunk", false);
        }

        // Use LF for the generated context so the input is identical on Windows and Linux.
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title))
        {
            builder.Append("Document: ").Append(title).Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(sectionPath))
        {
            builder.Append("Section: ").Append(sectionPath).Append('\n');
        }

        if (builder.Length > 0)
        {
            builder.Append('\n');
        }

        // Keep the persisted chunk text verbatim, including its whitespace and line endings.
        builder.Append(chunkText);
        var inputText = builder.ToString();
        var tokenCount = tokenizer.CountTokens(inputText);

        if (tokenCount > maximumTokens)
        {
            throw new EmbeddingException("input_too_large_rechunk_with_smaller_limit", false);
        }

        if (tokenCount <= 0)
        {
            throw new EmbeddingException("empty_chunk", false);
        }

        // Saved embeddings are verified against the hash of the exact text sent to Azure.
        var inputHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(inputText)));
        
        return new EmbeddingInput(chunkId, inputText, inputHash, tokenCount);
    }
}
