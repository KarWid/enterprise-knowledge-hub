using EnterpriseKnowledgeHub.BuildingBlocks.Text;

namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

public sealed class ChatConversation
{
    private const int TitleLimit = 120;

    private ChatConversation()
    {
    }

    public ChatConversation(Guid organizationId, Guid userId, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        OrganizationId = organizationId;
        UserId = userId;
        CreatedAt = now;
        UpdatedAt = now;
        Revision = Guid.NewGuid();
    }

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid UserId { get; private set; }
    public string? Title { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid Revision { get; private set; }

    internal ChatTurn AddTurn(
        string question, 
        string answer, 
        bool hasSufficientContext, 
        string citationsJson, 
        DateTimeOffset now)
    {
        var createdAt = now > UpdatedAt ? now : UpdatedAt.AddTicks(1);
        var turn = new ChatTurn(Id, question, answer, hasSufficientContext, citationsJson, createdAt);

        Title ??= TextTruncation.Truncate(question, TitleLimit);
        UpdatedAt = turn.CreatedAt;
        Revision = Guid.NewGuid();

        return turn;
    }
}
