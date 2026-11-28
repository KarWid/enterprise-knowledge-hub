namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public sealed class DocumentEmbeddingUsage
{
    internal const int MaximumProviderRequestIdLength = 256;

    public Guid RequestId { get; init; }
    public Guid OrganizationId { get; init; }
    public Guid DocumentId { get; init; }
    public string EmbeddingProfileId { get; init; } = "";
    public long? InputTokens { get; }
    public string? ProviderRequestId { get; init; }
    public DateTime RecordedAtUtc { get; init; }

    public DocumentEmbeddingUsage(long? inputTokens)
    {
        if (inputTokens is < 0)
            throw new ArgumentOutOfRangeException(nameof(inputTokens), "Input token count cannot be negative.");

        InputTokens = inputTokens;
    }
}
