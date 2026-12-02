using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SharpMail.Core.Exceptions;

namespace SharpMail.Demo.Api.ErrorHandling;

internal sealed class EmailRequestExceptionHandler(
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            AttemptConflictException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Email attempt already exists with different content",
                Detail = exception.Message
            },
            RecipientWhitelistException => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Invalid recipient whitelist configuration",
                Detail = exception.Message
            },
            ArgumentException => new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid email request",
                Detail = exception.Message
            },
            _ => null
        };

        if (problem is null)
        {
            return ValueTask.FromResult(false);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem
        });
    }
}
