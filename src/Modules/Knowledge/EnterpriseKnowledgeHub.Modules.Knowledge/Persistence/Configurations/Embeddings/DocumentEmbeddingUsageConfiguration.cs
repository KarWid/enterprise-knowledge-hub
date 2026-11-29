using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class DocumentEmbeddingUsageConfiguration : IEntityTypeConfiguration<DocumentEmbeddingUsage>
{
    public void Configure(EntityTypeBuilder<DocumentEmbeddingUsage> builder)
    {
        builder.ToTable("DocumentEmbeddingUsage", "knowledge");

        builder.HasKey(item => item.RequestId);
        builder.Property(item => item.RequestId).ValueGeneratedNever();
        builder.Property(item => item.InputTokens);
        builder.Property(item => item.EmbeddingProfileId).HasMaxLength(64);
        builder.Property(item => item.ProviderRequestId).HasMaxLength(DocumentEmbeddingUsage.MaximumProviderRequestIdLength);

        // Keep the original IDs for reporting after the document or organization is deleted.
        builder.HasIndex(item => new { item.OrganizationId, item.DocumentId, item.RecordedAtUtc });
        builder.HasIndex(item => new { item.RecordedAtUtc, item.RequestId });
    }
}
