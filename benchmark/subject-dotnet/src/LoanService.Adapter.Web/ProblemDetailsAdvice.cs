using System.Diagnostics;
using LoanServicing.LoanService.Application.Error;
using LoanServicing.LoanService.Domain.Error;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Web;

/// <summary>
/// RFC 9457 Problem Details (ADR-0014). The switch over <see cref="DomainException"/> ends in a throwing
/// <c>default</c>; C# cannot check it for exhaustiveness, so a test enumerates the subclasses instead.
/// Every problem carries a stable <c>code</c> member; clients branch on it, not on the text.
/// </summary>
public sealed class ProblemDetailsAdvice(ILogger<ProblemDetailsAdvice> logger) : IExceptionFilter
{
    internal const string Validation = "validation";
    internal const string UnprocessableAmount = "unprocessable-amount";
    private const string ProblemJson = "application/problem+json";

    public void OnException(ExceptionContext context)
    {
        var path = context.HttpContext.Request.Path.Value ?? "";
        ProblemDetails? problem = context.Exception switch
        {
            DomainException e => Map(e, path),
            PaymentsMoved e => Moved(e, path),
            IdempotencyConflict e => Problem(
                StatusCodes.Status422UnprocessableEntity, IdempotencyConflict.ErrorCode, e.Code, "Idempotency key reused", e.Message, path),
            ConcurrentModification e => Problem(
                StatusCodes.Status409Conflict, ConcurrentModification.ErrorCode, e.Code, "Concurrent modification", e.Message, path),
            // The domain throws this for client mistakes (non-v7 id, payment before activation, rate out of range).
            // Logged at WARN, so a genuine bug that surfaces as a 400 stays visible.
            ArgumentException e => Rejected(e, path),
            _ => null,
        };
        if (problem is null)
        {
            return;
        }

        context.Result = Respond(problem);
        context.ExceptionHandled = true;
    }

    /// <summary>Binding and validation failures (bad UUID, missing header, unreadable JSON, DataAnnotations).</summary>
    public static IActionResult InvalidModelState(ActionContext context)
    {
        var errors = context.ModelState.Values
            .SelectMany(v => v.Errors)
            .Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage)
            .Where(m => !string.IsNullOrEmpty(m));
        var detail = string.Join("; ", errors);
        return Respond(Problem(
            StatusCodes.Status400BadRequest, Validation, Validation, "Validation failed",
            detail.Length == 0 ? "Request is not valid" : detail, context.HttpContext.Request.Path.Value ?? ""));
    }

    private static ProblemDetails Map(DomainException e, string path) => e switch
    {
        LoanNotFound => Problem(StatusCodes.Status404NotFound, e.Code, e.Code, "Loan not found", e.Message, path),
        IllegalTransition => Problem(StatusCodes.Status409Conflict, e.Code, e.Code, "Illegal transition", e.Message, path),
        CurrencyMismatch => Problem(
            StatusCodes.Status422UnprocessableEntity, UnprocessableAmount, e.Code, "Currency mismatch", e.Message, path),
        InvalidAmount => Problem(
            StatusCodes.Status422UnprocessableEntity, UnprocessableAmount, e.Code, "Invalid amount", e.Message, path),
        _ => throw new UnreachableException($"Domain exception {e.GetType().Name} has no problem mapping"),
    };

    private static ProblemDetails Moved(PaymentsMoved e, string path)
    {
        var problem = Problem(
            StatusCodes.Status410Gone, PaymentsMoved.ErrorCode, e.Code, "Payments moved", e.Message, path);
        problem.Extensions["paymentsEndpoint"] = PaymentsMoved.PaymentsEndpoint;
        return problem;
    }

    private ProblemDetails Rejected(ArgumentException e, string path)
    {
        logger.LogWarning(e, "Rejected request with {Exception}: {Message}", e.GetType().Name, e.Message);
        return Problem(StatusCodes.Status400BadRequest, Validation, Validation, "Validation failed", e.Message, path);
    }

    private static ProblemDetails Problem(int status, string type, string code, string title, string detail, string instance)
    {
        var problem = new ProblemDetails
        {
            Type = "/problems/" + type,
            Title = title,
            Status = status,
            Detail = detail,
            Instance = instance,
        };
        problem.Extensions["code"] = code;
        return problem;
    }

    private static ObjectResult Respond(ProblemDetails problem)
    {
        var result = new ObjectResult(problem) { StatusCode = problem.Status };
        result.ContentTypes.Add(ProblemJson);
        return result;
    }
}
