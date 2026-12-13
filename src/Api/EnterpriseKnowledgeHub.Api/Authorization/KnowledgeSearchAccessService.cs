using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Retrieval;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using Microsoft.AspNetCore.Authorization;

namespace EnterpriseKnowledgeHub.Api.Authorization;

internal sealed class KnowledgeSearchAccessService(
    IAuthorizationService authorization,
    IHttpContextAccessor httpContextAccessor) : IKnowledgeSearchAccessService
{
    public async Task<Guid> GetSearchableOrganizationIdAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = httpContextAccessor.HttpContext?.User;
        if (user is null || !user.Identities.Any(identity => identity.IsAuthenticated))
        {
            throw new UnauthorizedAccessException("Authentication is required to retrieve knowledge.");
        }

        var scope = new AuthorizationScope(cancellationToken);
        var result = await authorization.AuthorizeAsync(user, scope, Policies.Knowledge.Search);

        cancellationToken.ThrowIfCancellationRequested();

        if (!result.Succeeded || scope.OrganizationId is not { } organizationId)
        {
            throw new OrganizationAccessDeniedException("Knowledge search is denied in this Organization.");
        }

        return organizationId;
    }

    internal sealed class AuthorizationScope(CancellationToken cancellationToken)
    {
        public CancellationToken CancellationToken { get; } = cancellationToken;
        public Guid? OrganizationId { get; set; }
    }
}
