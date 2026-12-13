namespace EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;

public sealed record ChatResponseSchema<TResponse>(string Name, string JsonSchema)
    : IChatResponseSchema<TResponse> where TResponse : class;
