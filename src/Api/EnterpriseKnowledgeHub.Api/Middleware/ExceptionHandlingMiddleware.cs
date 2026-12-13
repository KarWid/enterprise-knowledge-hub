using EnterpriseKnowledgeHub.Application.Exceptions;
using EnterpriseKnowledgeHub.BuildingBlocks.Application.Chat;
using EnterpriseKnowledgeHub.BuildingBlocks.Domain;
using EnterpriseKnowledgeHub.Contracts.Errors;
using EnterpriseKnowledgeHub.Modules.Identity.Exceptions;
using EnterpriseKnowledgeHub.Modules.Organizations.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseKnowledgeHub.Api.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            var (statusCode, error) = HandleException(exception);

            LogException(context, exception, statusCode, error.Code);

            context.Response.StatusCode = statusCode;
            await context.Response.WriteAsJsonAsync(error, cancellationToken: context.RequestAborted);
        }
    }

    private void LogException(HttpContext context, Exception exception, int statusCode, string errorCode)
    {
        const string messageTemplate =
            "Request failed while processing {RequestMethod} {RequestPath}. TraceId: {TraceId}; StatusCode: {StatusCode}; ErrorCode: {ErrorCode}";

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(
                exception,
                messageTemplate,
                context.Request.Method,
                context.Request.Path,
                context.TraceIdentifier,
                statusCode,
                errorCode);

            return;
        }

        logger.LogWarning(
            exception,
            messageTemplate,
            context.Request.Method,
            context.Request.Path,
            context.TraceIdentifier,
            statusCode,
            errorCode);
    }

    private static (int StatusCode, ErrorResult Error) HandleException(Exception exception) => exception switch
    {
        OrganizationAccessDeniedException accessDeniedException => HandleOrganizationsException(accessDeniedException),
        OrganizationsDomainException organizationsException => HandleOrganizationsException(organizationsException),
        IdentityException identityException => HandleIdentityException(identityException),
        UserNotInvitedException applicationException => HandleApplicationException(applicationException),
        DomainException domainException => BadRequest("domain_validation_failed", domainException.Message),
        ArgumentException argumentException => BadRequest("invalid_request", argumentException.Message),
        UnauthorizedAccessException => Unauthorized(),
        ChatCompletionException { Unavailable: true } chat => (StatusCodes.Status503ServiceUnavailable,
            new ErrorResult(chat.Message, "Chat is temporarily unavailable.")),
        ChatCompletionException chat => (StatusCodes.Status502BadGateway,
            new ErrorResult(chat.Message, "The chat model did not return a usable response.")),
        DbUpdateConcurrencyException => Conflict(),
        _ => InternalServerError()
    };

    private static (int StatusCode, ErrorResult Error) HandleOrganizationsException(
        OrganizationsDomainException exception) => exception switch
    {
        OrganizationAccessDeniedException =>
            (StatusCodes.Status403Forbidden, new ErrorResult("organization_access_denied", "Access to this organization is denied.")),
        _ => BadRequest("organizations_domain_error", exception.Message)
    };

    private static (int StatusCode, ErrorResult Error) HandleIdentityException(
        IdentityException exception) => BadRequest("identity_domain_error", exception.Message);

    private static (int StatusCode, ErrorResult Error) HandleApplicationException(
        UserNotInvitedException _) =>
        (StatusCodes.Status403Forbidden, new ErrorResult("user_not_invited", "This account is not authorized to access the application."));

    private static (int StatusCode, ErrorResult Error) BadRequest(string code, string message) =>
        (StatusCodes.Status400BadRequest, new ErrorResult(code, message));

    private static (int StatusCode, ErrorResult Error) Unauthorized() =>
        (StatusCodes.Status401Unauthorized, new ErrorResult("unauthorized", "Authentication is required."));

    private static (int StatusCode, ErrorResult Error) Conflict() =>
        (StatusCodes.Status409Conflict, new ErrorResult("concurrency_conflict", "The resource was changed by another request. Please retry."));

    private static (int StatusCode, ErrorResult Error) InternalServerError() =>
        (StatusCodes.Status500InternalServerError, new ErrorResult("internal_server_error", "An unexpected error occurred."));
}
