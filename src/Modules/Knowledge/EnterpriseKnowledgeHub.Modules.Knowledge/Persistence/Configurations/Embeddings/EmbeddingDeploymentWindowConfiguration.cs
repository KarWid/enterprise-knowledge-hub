using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;

internal sealed class EmbeddingDeploymentWindowConfiguration : IEntityTypeConfiguration<EmbeddingDeploymentWindow>
{
    public void Configure(EntityTypeBuilder<EmbeddingDeploymentWindow> builder)
    {
        builder.ToTable("EmbeddingDeploymentWindows", "knowledge");
        builder.HasKey(item => new { item.DeploymentKey, item.WindowStartUtc });
        builder.Property(item => item.DeploymentKey).HasMaxLength(64);
        builder.HasIndex(item => item.WindowStartUtc);
    }
}
