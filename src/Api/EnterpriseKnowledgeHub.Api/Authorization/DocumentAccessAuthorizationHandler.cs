using EnterpriseKnowledgeHub.BuildingBlocks.Application.Security;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using Microsoft.AspNetCore.Authorization;

namespace EnterpriseKnowledgeHub.Api.Authorization;

public sealed class DocumentAccessAuthorizationHandler(IOrganizationAccessService organizationAccessService)
    : AuthorizationHandler<DocumentAccessRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        DocumentAccessRequirement requirement)
    {
        try
        {
            var scope = context.Resource as KnowledgeSearchAccessService.AuthorizationScope;
            var membership = await organizationAccessService
                .GetCurrentOrganizationMembershipAsync(scope?.CancellationToken ?? CancellationToken.None);

            if (requirement.Allows(membership.Role))
            {
                if (scope is not null)
                {
                    scope.OrganizationId = membership.OrganizationId;
                }

                context.Succeed(requirement);
            }
        }
        catch (OrganizationAccessDeniedException)
        {
            context.Fail();
        }
    }
}
