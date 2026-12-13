using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Api.Mappers;
using EnterpriseKnowledgeHub.Contracts.Chat;
using EnterpriseKnowledgeHub.Contracts.Errors;
using EnterpriseKnowledgeHub.Modules.Chat.Application;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace EnterpriseKnowledgeHub.Api.Controllers;

[Route("api/chat")]
[Authorize(Policy = Policies.Knowledge.Search)]
public sealed class ChatController(IMediator mediator) : ApiControllerBase
{
    [HttpPost("ask")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [SwaggerOperation(OperationId = "AskChatQuestion")]
    [ProducesResponseType(typeof(AskQuestionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<AskQuestionResponse> Ask([FromBody] AskQuestionRequest request, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new AskQuestion(request.Question), cancellationToken);

        return ChatMapper.MapToAskQuestionResponse(result);
    }
}
