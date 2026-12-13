namespace EnterpriseKnowledgeHub.Contracts.Chat;

public sealed record AskQuestionResponse(
    string Answer, 
    IReadOnlyList<ChatCitationResponse> Citations);

public sealed record ChatCitationResponse(
    string Id, 
    Guid DocumentId, 
    string DocumentTitle, 
    Guid ChunkId, 
    string? SectionPath, 
    string Text);
