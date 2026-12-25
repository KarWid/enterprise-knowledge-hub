using System.Net;
using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Api.Mappers;
using EnterpriseKnowledgeHub.Application.Queries.GetCurrentUserOverview;
using EnterpriseKnowledgeHub.Contracts.Identity.GetMe;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace EnterpriseKnowledgeHub.Api.Controllers;

[Route("api/me")]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class MeController(IMediator _mediator, IAuthorizationService _authorization) : ApiControllerBase()
{
    [HttpGet]
    [SwaggerOperation(OperationId = "GetMe")]
    [ProducesResponseType(typeof(CurrentUserResponse), (int)HttpStatusCode.OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetCurrentUserOverviewQuery(), cancellationToken);
        var organizations = new List<MeOrganizationItem>(result.Organizations.Count);

        foreach (var organization in result.Organizations)
        {
            var allowedPolicies = await GetAllowedPoliciesAsync(organization, cancellationToken);
            organizations.Add(CurrentUserMapper.MapToMeOrganizationItem(organization, allowedPolicies));
        }

        return Ok(CurrentUserMapper.MapToCurrentUserResponse(result, organizations));
    }

    private async Task<IReadOnlyList<string>> GetAllowedPoliciesAsync(
        OrganizationOverviewItem organization,
        CancellationToken cancellationToken)
    {
        var resource = new CurrentUserOrganizationPolicyResource(organization);
        var allowedPolicies = new List<string>(Policies.OrganizationOverview.Count);
        
        foreach (var policy in Policies.OrganizationOverview)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((await _authorization.AuthorizeAsync(User, resource, policy)).Succeeded)
            {
                allowedPolicies.Add(policy);
            }
        }

        return allowedPolicies;
    }
}
