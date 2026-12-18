using System.Diagnostics;
using LoanServicing.Payments.Domain.Error;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Payments.Adapter.Web;

/// <summary>RFC 9457 Problem Details, with the same shape and codes as loan-service (ADR-0014).</summary>
public sealed class ProblemDetailsExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        var problem = Map(exception);
        if (problem is null)
        {
            return false;
        }

        problem.Instance = httpContext.Request.Path;
        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    internal static ProblemDetails? Map(Exception exception)
    {
        switch (exception)
        {
            case DomainException ex:
                // A new DomainException subtype must be mapped here; a reflection test guards it.
                var problem = ex switch
                {
                    PaymentNotFound => Problem(StatusCodes.Status404NotFound, "payment-not-found",
                        "Payment not found", ex),
                    InvalidPayment => Problem(StatusCodes.Status422UnprocessableEntity, "unprocessable-payment",
                        "Unprocessable payment", ex),
                    IdempotencyConflict => Problem(StatusCodes.Status422UnprocessableEntity, "idempotency-conflict",
                        "Idempotency key reused", ex),
                    DuplicateIdempotencyKey => Problem(StatusCodes.Status409Conflict, "duplicate-idempotency-key",
                        "Request in progress", ex),
                    SagaConcurrentModification => Problem(StatusCodes.Status409Conflict, "concurrent-modification",
                        "Concurrent modification", ex),
                    _ => throw new UnreachableException($"Unmapped domain error {ex.GetType().Name}"),
                };
                problem.Extensions["code"] = ex.Code;
                return problem;
            case ArgumentException ex:
                return Validation(ex.Message);
            default:
                return null;
        }
    }

    /// <summary>Unknown currency, malformed amount, malformed body.</summary>
    internal static ProblemDetails Validation(string? detail)
    {
        var problem = Problem(StatusCodes.Status400BadRequest, "validation", "Validation failed", detail);
        problem.Extensions["code"] = "validation";
        return problem;
    }

    private static ProblemDetails Problem(int status, string type, string title, Exception ex) =>
        Problem(status, type, title, ex.Message);

    private static ProblemDetails Problem(int status, string type, string title, string? detail) => new()
    {
        Status = status,
        Type = "/problems/" + type,
        Title = title,
        Detail = detail,
    };
}
