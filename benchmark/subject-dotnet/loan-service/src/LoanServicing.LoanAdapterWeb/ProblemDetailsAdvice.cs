using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanDomain.Error;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterWeb;

/// <summary>
/// Maps errors to RFC 9457 Problem Details (ADR-0014). <c>type</c> is <c>/problems/&lt;name&gt;</c> and the body adds a
/// <c>code</c> extension member; clients branch on <c>code</c>, never on message text.
/// </summary>
public sealed class ProblemDetailsAdvice : IExceptionFilter
{
    internal const string UnexpectedDetail = "An unexpected error occurred";

    private readonly ILogger<ProblemDetailsAdvice> _log;

    public ProblemDetailsAdvice(ILogger<ProblemDetailsAdvice> log)
    {
        _log = log;
    }

    public void OnException(ExceptionContext context)
    {
        context.Result = Map(context.Exception).ToResult();
        context.ExceptionHandled = true;
    }

    internal Problem Map(Exception e) => e switch
    {
        // Match names every domain exception: a new one does not compile until it is mapped.
        DomainException domain => domain.Match(
            loanNotFound: x => Problem.Of(404, "loan-not-found", x.Code, x.Message),
            illegalTransition: x => Problem.Of(409, "illegal-transition", x.Code, x.Message),
            currencyMismatch: x => Problem.Of(422, "unprocessable-amount", x.Code, x.Message),
            invalidAmount: x => Problem.Of(422, "unprocessable-amount", x.Code, x.Message)),
        IdempotencyConflict conflict => Problem.Of(422, "idempotency-conflict", "idempotency-conflict", conflict.Message),
        PaymentsMoved moved => Problem.Of(410, "payments-moved", "payments-moved", moved.Message)
            .With("replacement", "POST /v1/payments"),
        ConcurrentModification c => Problem.Of(409, "concurrent-modification", "concurrent-modification", c.Message),
        // A missing argument is a bug (a NullPointerException in Java), not bad input.
        ArgumentNullException => Unexpected(e),
        // Domain value-object checks (IllegalArgumentException in Java).
        ArgumentException argument => Problem.Validation(argument is NoDetailArgumentException ? null : argument.Message),
        _ => Unexpected(e),
    };

    internal Problem Unexpected(Exception e)
    {
        _log.LogError(e, "Unhandled exception");
        return Problem.Of(500, "internal-error", "internal-error", UnexpectedDetail);
    }
}

/// <summary>An <see cref="ArgumentException"/> whose problem has no <c>detail</c>, like a Java exception with a null message.</summary>
internal sealed class NoDetailArgumentException : ArgumentException
{
}
