using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Configurations;
using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence;

public sealed class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    public DbSet<ChatConversation> Conversations => Set<ChatConversation>();
    public DbSet<ChatTurn> Turns => Set<ChatTurn>();
    public DbSet<ChatUsageRecord> UsageRecords => Set<ChatUsageRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("chat");

        modelBuilder.ApplyConfiguration(new ChatConversationConfiguration());
        modelBuilder.ApplyConfiguration(new ChatTurnConfiguration());
        modelBuilder.ApplyConfiguration(new ChatUsageRecordConfiguration());
    }
}
