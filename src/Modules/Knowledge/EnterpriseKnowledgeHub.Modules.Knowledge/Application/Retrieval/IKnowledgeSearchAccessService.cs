namespace EnterpriseKnowledgeHub.Modules.Knowledge.Application.Retrieval;

internal interface IKnowledgeSearchAccessService
{
    Task<Guid> GetSearchableOrganizationIdAsync(CancellationToken cancellationToken);
}
