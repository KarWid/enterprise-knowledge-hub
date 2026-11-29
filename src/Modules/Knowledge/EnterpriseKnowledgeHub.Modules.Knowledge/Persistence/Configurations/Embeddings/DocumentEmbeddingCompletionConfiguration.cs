using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class DocumentEmbeddingCompletionConfiguration : IEntityTypeConfiguration<DocumentEmbeddingCompletion>
{
    public void Configure(EntityTypeBuilder<DocumentEmbeddingCompletion> builder)
    {
        builder.ToTable("DocumentEmbeddingCompletions", "knowledge");
        
        builder.HasKey(item => new { item.OrganizationId, item.ChunkSetId, item.EmbeddingProfileId });
        builder.Property(item => item.EmbeddingProfileId).HasMaxLength(64);

        builder.HasOne<DocumentChunkingJob>()
            .WithMany()
            .HasForeignKey(item => new { item.OrganizationId, item.DocumentId, item.ChunkSetId })
            .HasPrincipalKey(chunking => new { chunking.OrganizationId, chunking.DocumentId, chunking.Id })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<EmbeddingProfile>()
            .WithMany()
            .HasForeignKey(item => item.EmbeddingProfileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
