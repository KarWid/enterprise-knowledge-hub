using EnterpriseKnowledgeHub.Modules.Knowledge.Domain;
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

        builder.HasIndex(item => new { item.OrganizationId, item.DocumentId, item.RecordedAtUtc });
        builder.HasIndex(item => new { item.RecordedAtUtc, item.RequestId });
        
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(item => new { item.OrganizationId, item.DocumentId })
            .HasPrincipalKey(document => new { document.OrganizationId, document.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
