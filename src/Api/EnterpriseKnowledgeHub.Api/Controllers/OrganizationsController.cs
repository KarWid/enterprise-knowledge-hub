using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Api.Mappers;
using EnterpriseKnowledgeHub.Contracts.Organizations;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.AcceptOrganizationInvitation;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Invitations.InviteUserToOrganization;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Organizations.CreateOrganization;
using EnterpriseKnowledgeHub.Modules.Organizations.Application.Organizations.GetUserOrganizations;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace EnterpriseKnowledgeHub.Api.Controllers;

[Route("api/organizations")]
[Authorize]
public class OrganizationsController(IMediator _mediator) : ApiControllerBase()
{
    [HttpGet]
    [SwaggerOperation(OperationId = "GetOrganizations")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetUserOrganizationsQuery(), cancellationToken);

        var response = result.Organizations
            .Select(o => new OrganizationResponse(o.Id, o.Name, o.Role.ToString()))
            .ToList();

        return Ok(response);
    }

    [HttpPost]
    [SwaggerOperation(OperationId = "CreateOrganization")]
    public async Task<IActionResult> Create(
        [FromBody] CreateOrganizationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new CreateOrganizationCommand(request.Name), cancellationToken);

        var response = new OrganizationResponse(result.Id, result.Name, "OrganizationOwner"); // TODO @KWidla

        return CreatedAtAction(nameof(Get), response);
    }

    [HttpPost("{organizationId:guid}/invitations")]
    [Authorize(Policy = Policies.Organizations.Invite)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [SwaggerOperation(OperationId = "InviteUserToOrganization")]
    [ProducesResponseType(typeof(OrganizationInvitationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Invite(
        Guid organizationId,
        [FromBody] InviteUserRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new InviteUserToOrganizationCommand(organizationId, request.Email, request.ResendInvitation),
            cancellationToken);

        return Ok(OrganizationMapper.MapToOrganizationInvitationResponse(result));
    }

    [HttpPost("invitations/{invitationId:guid}/accept")]
    [SwaggerOperation(OperationId = "AcceptOrganizationInvitation")]
    [ProducesResponseType(typeof(OrganizationResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> AcceptInvitation(
        Guid invitationId,
        [FromBody] AcceptOrganizationInvitationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new AcceptOrganizationInvitationCommand(invitationId, request.Token), cancellationToken);

        var response = new OrganizationResponse(result.OrganizationId, result.OrganizationName, result.Role);

        return Ok(response);
    }
}
