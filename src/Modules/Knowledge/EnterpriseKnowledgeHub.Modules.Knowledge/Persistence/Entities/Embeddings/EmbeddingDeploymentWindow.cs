namespace EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;

public sealed class EmbeddingDeploymentWindow
{
    public string DeploymentKey { get; set; } = "";
    public DateTime WindowStartUtc { get; set; }
    public int Requests { get; set; }
    public long Tokens { get; set; }
}
