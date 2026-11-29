using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class DocumentEmbeddingJobConfiguration : IEntityTypeConfiguration<DocumentEmbeddingJob>
{
    public void Configure(EntityTypeBuilder<DocumentEmbeddingJob> builder)
    {
        builder.ToTable("DocumentEmbeddingJobs", "knowledge");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.EmbeddingProfileId).HasMaxLength(64);
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(item => item.LastError).HasMaxLength(128);

        builder.HasIndex(item => new { item.OrganizationId, item.ChunkSetId, item.EmbeddingProfileId }).IsUnique();
        builder.HasIndex(item => item.EmbeddingProfileId);
        builder.HasIndex(item => new { item.EmbeddingProfileId, item.NextAttemptAt, item.Id })
            .HasDatabaseName("IX_EmbeddingJobs_Runnable")
            .HasFilter("[Status] = 'Pending'");
        builder.HasIndex(item => new { item.EmbeddingProfileId, item.LeaseExpiresAt, item.Id })
            .HasDatabaseName("IX_EmbeddingJobs_Expired")
            .HasFilter("[Status] = 'Processing'");
        builder.HasIndex(item => new { item.CompletedAtUtc, item.Id })
            .HasDatabaseName("IX_EmbeddingJobs_Cleanup")
            .HasFilter("[Status] = 'Completed'");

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
