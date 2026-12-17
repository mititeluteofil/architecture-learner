namespace LoanServicing.LoanDomain.Error;

/// <summary>Root of the domain error hierarchy (ADR-0007). Each subtype has a stable code.</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string message) : base(message)
    {
    }

    /// <summary>Stable machine-readable code; part of the public API.</summary>
    public abstract string Code { get; }

    /// <summary>
    /// Names every subtype, so a fifth one breaks the build of each caller until it is handled (the same idiom as
    /// <c>LoanState.Match</c>; the web adapter maps errors to HTTP with it, ADR-0014).
    /// </summary>
    public abstract T Match<T>(
        Func<LoanNotFound, T> loanNotFound,
        Func<IllegalTransition, T> illegalTransition,
        Func<CurrencyMismatch, T> currencyMismatch,
        Func<InvalidAmount, T> invalidAmount);
}
