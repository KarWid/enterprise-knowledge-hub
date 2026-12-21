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
            Guid organizationId;
            string role;
            
            if (context.Resource is CurrentUserOrganizationPolicyResource currentUserOrganization)
            {
                organizationId = currentUserOrganization.Membership.Id;
                role = currentUserOrganization.Membership.Role.ToString();
            }
            else
            {
                var membership = await organizationAccessService
                    .GetCurrentOrganizationMembershipAsync(scope?.CancellationToken ?? CancellationToken.None);
                organizationId = membership.OrganizationId;
                role = membership.Role;
            }

            if (requirement.Allows(role))
            {
                if (scope is not null)
                {
                    scope.OrganizationId = organizationId;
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
