using EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence.Configurations;

internal sealed class ChatTurnConfiguration : IEntityTypeConfiguration<ChatTurn>
{
    public void Configure(EntityTypeBuilder<ChatTurn> builder)
    {
        builder.Property(turn => turn.Id).ValueGeneratedNever();
        builder.HasOne<ChatConversation>()
            .WithMany()
            .HasForeignKey(turn => turn.ConversationId);
        builder.HasIndex(turn => new { turn.ConversationId, turn.CreatedAt, turn.Id });
    }
}
