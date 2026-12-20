using System.ComponentModel.DataAnnotations;
using EnterpriseKnowledgeHub.Api.Authorization;
using EnterpriseKnowledgeHub.Api.Mappers;
using EnterpriseKnowledgeHub.Contracts.Chat;
using EnterpriseKnowledgeHub.Contracts.Errors;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.AskConversationQuestion;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.CreateConversation;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.GetConversation;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Conversations.ListConversations;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetChatUsage;
using EnterpriseKnowledgeHub.Modules.Chat.Application.Usage.GetOrganizationChatUsage;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.Annotations;

namespace EnterpriseKnowledgeHub.Api.Controllers;

[Route("api/chat")]
[Authorize(Policy = Policies.Knowledge.Search)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ChatController(IMediator mediator) : ApiControllerBase
{
    [HttpPost("conversations")]
    [SwaggerOperation(OperationId = "CreateChatConversation")]
    [ProducesResponseType(typeof(ConversationSummaryResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<ConversationSummaryResponse>> Create(CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new CreateConversationCommand(), cancellationToken);
        return CreatedAtAction(nameof(Get), new { conversationId = result.Id }, ChatMapper.MapConversationSummary(result));
    }

    [HttpGet("conversations")]
    [SwaggerOperation(OperationId = "GetChatConversations")]
    [ProducesResponseType(typeof(ConversationPageResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ConversationPageResponse>> List(
        CancellationToken cancellationToken,
        [FromQuery, StringLength(64)] string? cursor = null)
    {
        if (!ChatMapper.TryParseConversationCursor(cursor, out var parsedCursor))
        {
            return BadRequest(new ErrorResult("invalid_conversation_cursor", "The conversation cursor is invalid."));
        }

        var result = await mediator.Send(new ListConversationsQuery(parsedCursor), cancellationToken);
        return ChatMapper.MapConversationPage(result);
    }

    [HttpGet("conversations/{conversationId:guid}")]
    [SwaggerOperation(OperationId = "GetChatConversation")]
    [ProducesResponseType(typeof(ConversationDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ConversationDetailResponse>> Get(Guid conversationId, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetConversationQuery(conversationId), cancellationToken);
        return result is null ? NotFound() : Ok(ChatMapper.MapConversation(result));
    }

    [HttpPost("conversations/{conversationId:guid}/questions")]
    [SwaggerOperation(OperationId = "AskChatConversationQuestion")]
    [ProducesResponseType(typeof(ChatTurnResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ErrorResult), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ChatTurnResponse>> AskInConversation(
        Guid conversationId, 
        [FromBody] ConversationQuestionRequest request, 
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new AskConversationQuestionCommand(conversationId, request.Question), cancellationToken);
        return result is null ? NotFound() : Ok(ChatMapper.MapTurn(result));
    }

    [HttpGet("usage")]
    [SwaggerOperation(OperationId = "GetChatUsage")]
    [ProducesResponseType(typeof(ChatUsageResponse), StatusCodes.Status200OK)]
    public async Task<ChatUsageResponse> GetUsage(CancellationToken cancellationToken)
    {
        return ChatMapper.MapUsage(await mediator.Send(new GetChatUsageQuery(), cancellationToken));
    }

    [HttpGet("usage/organization")]
    [Authorize(Policy = Policies.Chat.OrganizationUsage)]
    [SwaggerOperation(OperationId = "GetOrganizationChatUsage")]
    [ProducesResponseType(typeof(ChatUsageResponse), StatusCodes.Status200OK)]
    public async Task<ChatUsageResponse> GetOrganizationUsage(CancellationToken cancellationToken)
    {
        return ChatMapper.MapUsage(await mediator.Send(new GetOrganizationChatUsageQuery(), cancellationToken));
    }
}
