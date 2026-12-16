using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence.Configurations;

internal sealed class ChatUsageRecordConfiguration : IEntityTypeConfiguration<ChatUsageRecord>
{
    public void Configure(EntityTypeBuilder<ChatUsageRecord> builder)
    {
        // Usage remains reportable independently of conversation retention.
        builder.Property(record => record.Id).ValueGeneratedNever();
        builder.HasIndex(record => new { record.OrganizationId, record.UserId });
    }
}
