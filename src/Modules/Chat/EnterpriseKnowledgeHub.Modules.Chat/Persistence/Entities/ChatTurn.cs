namespace EnterpriseKnowledgeHub.Modules.Chat.Persistence.Entities;

public sealed class ChatTurn
{
    private ChatTurn()
    {
    }

    internal ChatTurn(
        Guid conversationId,
        string question,
        string answer,
        bool hasSufficientContext,
        string citationsJson,
        DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        ConversationId = conversationId;
        Question = question;
        Answer = answer;
        HasSufficientContext = hasSufficientContext;
        CitationsJson = citationsJson;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public string Question { get; private set; } = null!;
    public string Answer { get; private set; } = null!;
    public bool HasSufficientContext { get; private set; }
    public string CitationsJson { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }
}
