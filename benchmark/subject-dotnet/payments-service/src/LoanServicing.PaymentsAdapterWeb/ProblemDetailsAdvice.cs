using LoanServicing.PaymentsDomain.Error;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// Maps errors to RFC 9457 Problem Details (ADR-0014). <c>type</c> is <c>/problems/&lt;name&gt;</c> and the body adds a
/// <c>code</c> extension member; clients branch on <c>code</c>, never on message text. A concurrent modification is not
/// mapped and so answers 500, as in Java.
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
            invalidPayment: x => Problem.Of(422, "invalid-payment", x.Code, x.Message),
            paymentNotFound: x => Problem.Of(404, "payment-not-found", x.Code, x.Message)),
        IdempotencyConflict conflict => Problem.Of(422, "idempotency-conflict", "idempotency-conflict", conflict.Message),
        // A missing argument is a bug (a NullPointerException in Java), not bad input.
        ArgumentNullException => Unexpected(e),
        // Bad ids and unknown currencies (IllegalArgumentException in Java).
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
