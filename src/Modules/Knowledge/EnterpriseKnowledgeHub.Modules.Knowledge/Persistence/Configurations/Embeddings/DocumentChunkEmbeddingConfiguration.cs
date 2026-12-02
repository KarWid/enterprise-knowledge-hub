using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class DocumentChunkEmbeddingConfiguration : IEntityTypeConfiguration<DocumentChunkEmbedding>
{
    public void Configure(EntityTypeBuilder<DocumentChunkEmbedding> builder)
    {
        builder.ToTable("DocumentChunkEmbeddings", "knowledge");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.EmbeddingProfileId).HasMaxLength(64);
        builder.Property(item => item.InputHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(item => item.Vector).HasColumnType("vector(1536)");

        builder.HasIndex(item => new { item.OrganizationId, item.DocumentChunkId, item.EmbeddingProfileId }).IsUnique();
        builder.HasIndex(item => new { item.OrganizationId, item.ChunkSetId, item.EmbeddingProfileId, item.DocumentChunkId });

        builder.HasOne<DocumentChunk>()
            .WithMany()
            .HasForeignKey(item => new { item.OrganizationId, item.DocumentId, item.ChunkSetId, item.DocumentChunkId })
            .HasPrincipalKey(chunk => new { chunk.OrganizationId, chunk.DocumentId, chunk.ChunkingId, chunk.Id })
            .OnDelete(DeleteBehavior.Cascade);
            
        builder.HasOne<EmbeddingProfile>()
            .WithMany()
            .HasForeignKey(item => item.EmbeddingProfileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
