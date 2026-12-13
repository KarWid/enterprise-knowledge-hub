namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

public interface IChatResponseSchema<TResponse> where TResponse : class
{
    string Name { get; }
    string JsonSchema { get; }
}
