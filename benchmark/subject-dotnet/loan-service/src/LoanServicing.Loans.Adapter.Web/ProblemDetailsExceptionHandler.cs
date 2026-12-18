using System.Diagnostics;
using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Domain.Error;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web;

/// <summary>RFC 9457 Problem Details and the error mapping table (ADR-0014).</summary>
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
                    LoanNotFound => Problem(StatusCodes.Status404NotFound, "loan-not-found", "Loan not found", ex),
                    ConcurrentModification => Problem(StatusCodes.Status409Conflict, "concurrent-modification",
                        "Concurrent modification", ex),
                    IllegalTransition => Problem(StatusCodes.Status409Conflict, "illegal-transition",
                        "Illegal transition", ex),
                    CurrencyMismatch => Problem(StatusCodes.Status422UnprocessableEntity, "unprocessable-amount",
                        "Unprocessable amount", ex),
                    InvalidAmount => Problem(StatusCodes.Status422UnprocessableEntity, "unprocessable-amount",
                        "Unprocessable amount", ex),
                    _ => throw new UnreachableException($"Unmapped domain error {ex.GetType().Name}"),
                };
                problem.Extensions["code"] = ex.Code;
                return problem;
            case IdempotencyConflict ex:
                var conflict = Problem(StatusCodes.Status422UnprocessableEntity, "idempotency-conflict",
                    "Idempotency key reused", ex);
                conflict.Extensions["code"] = "idempotency-conflict";
                return conflict;
            case PaymentEndpointGone ex:
                var gone = Problem(StatusCodes.Status410Gone, "gone", "Endpoint removed", ex);
                gone.Extensions["code"] = "gone";
                gone.Extensions["alternate"] = ex.Alternate;
                return gone;
            case ArgumentException ex:
                return Validation(ex.Message);
            default:
                return null;
        }
    }

    /// <summary>Bad UUID version, term or rate out of range, unknown currency, malformed amount.</summary>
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
