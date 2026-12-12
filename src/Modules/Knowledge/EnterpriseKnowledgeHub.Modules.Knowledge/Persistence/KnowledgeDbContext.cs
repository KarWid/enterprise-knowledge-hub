using EnterpriseKnowledgeHub.Modules.Knowledge.Domain;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence.Configurations.Embeddings;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public sealed class KnowledgeDbContext(DbContextOptions<KnowledgeDbContext> options) : DbContext(options)
{
    internal DbContextOptions<KnowledgeDbContext> ContextOptions { get; } = options;

    public DbSet<Document> Documents => Set<Document>();
    public DbSet<UploadInboxItem> UploadInbox => Set<UploadInboxItem>();
    public DbSet<DocumentTextExtraction> DocumentTextExtractions => Set<DocumentTextExtraction>();
    public DbSet<DocumentChunkingJob> DocumentChunkingJobs => Set<DocumentChunkingJob>();
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
    public DbSet<EmbeddingProfile> EmbeddingProfiles => Set<EmbeddingProfile>();
    public DbSet<DocumentEmbeddingJob> DocumentEmbeddingJobs => Set<DocumentEmbeddingJob>();
    public DbSet<DocumentChunkEmbedding> DocumentChunkEmbeddings => Set<DocumentChunkEmbedding>();
    public DbSet<DocumentEmbeddingUsage> DocumentEmbeddingUsage => Set<DocumentEmbeddingUsage>();
    public DbSet<DocumentEmbeddingCompletion> DocumentEmbeddingCompletions => Set<DocumentEmbeddingCompletion>();
    public DbSet<EmbeddingDeploymentWindow> EmbeddingDeploymentWindows => Set<EmbeddingDeploymentWindow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new DocumentConfiguration());
        modelBuilder.ApplyConfiguration(new UploadInboxItemConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentTextExtractionConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentChunkingJobConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentChunkConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentEmbeddingCompletionConfiguration());
        modelBuilder.ApplyConfiguration(new EmbeddingDeploymentWindowConfiguration());
        modelBuilder.ApplyConfiguration(new EmbeddingProfileConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentEmbeddingJobConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentChunkEmbeddingConfiguration());
        modelBuilder.ApplyConfiguration(new DocumentEmbeddingUsageConfiguration());
    }
}
