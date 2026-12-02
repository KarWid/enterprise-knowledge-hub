using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class EmbeddingProfileConfiguration : IEntityTypeConfiguration<EmbeddingProfile>
{
    public void Configure(EntityTypeBuilder<EmbeddingProfile> builder)
    {
        builder.ToTable("EmbeddingProfiles", "knowledge", table =>
            table.HasCheckConstraint("CK_EmbeddingProfiles_Dimensions", "[Dimensions] = 1536"));
            
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasMaxLength(64).ValueGeneratedNever();
        builder.Property(item => item.Provider).HasMaxLength(32);
        builder.Property(item => item.Model).HasMaxLength(128);
        builder.Property(item => item.ModelVersion).HasMaxLength(64);
        builder.Property(item => item.InputFormatVersion).HasMaxLength(64);
    }
}
