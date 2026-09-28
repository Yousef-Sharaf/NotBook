using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NotBook.Application.Exceptions;

namespace NotBook.APIs.ErrorHandling
{
    // Turns any exception that escapes a request into an RFC 7807 ProblemDetails body:
    //   { type, title, status, detail, code, traceId }
    // `code` is stable and machine-readable; `traceId` lets a user-reported error be
    // found in the structured logs. Unexpected exceptions never leak their message.
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly IProblemDetailsService _problemDetails;
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
        {
            _problemDetails = problemDetails;
            _logger = logger;
        }

        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var (status, title, detail, code) = exception switch
            {
                NotFoundException e => (StatusCodes.Status404NotFound, "Not found", e.Message, e.Code),
                BusinessRuleException e => (StatusCodes.Status400BadRequest, "Invalid request", e.Message, e.Code),
                ForbiddenException e => (StatusCodes.Status403Forbidden, "Forbidden", e.Message, e.Code),
                AuthenticationFailedException e => (StatusCodes.Status401Unauthorized, "Authentication failed", e.Message, e.Code),
                ConflictException e => (StatusCodes.Status409Conflict, "Conflict", e.Message, e.Code),
                DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflict",
                    "Someone else changed this at the same time. Please try again.", "concurrency_conflict"),
                BadHttpRequestException e => (e.StatusCode, "Bad request", "The request could not be read.", "bad_request"),
                OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested =>
                    (499, "Client closed request", "The request was cancelled.", "cancelled"),
                _ => (StatusCodes.Status500InternalServerError, "Something went wrong",
                    "An unexpected error occurred. Please try again later.", "internal_error")
            };

            if (status >= 500)
                _logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
            else
                _logger.LogInformation("Request failed with {Status} ({Code}): {Message}", status, code, exception.Message);

            httpContext.Response.StatusCode = status;

            return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                Exception = exception,
                ProblemDetails = new ProblemDetails
                {
                    Status = status,
                    Title = title,
                    Detail = detail,
                    Extensions = { ["code"] = code }
                }
            });
        }
    }
}
