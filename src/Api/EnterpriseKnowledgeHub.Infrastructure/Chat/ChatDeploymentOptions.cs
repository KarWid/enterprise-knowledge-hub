namespace EnterpriseKnowledgeHub.Infrastructure.Chat;

internal sealed class ChatDeploymentOptions
{
    public const string SectionName = "AI:Chat";

    public string? DeploymentName { get; set; }
    public int MaxOutputTokenCount { get; set; } = 1024;
}
