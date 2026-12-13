namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

public sealed class ChatCompletionException(string errorCode, bool unavailable = false) : Exception(errorCode)
{
    public bool Unavailable { get; } = unavailable;
}
