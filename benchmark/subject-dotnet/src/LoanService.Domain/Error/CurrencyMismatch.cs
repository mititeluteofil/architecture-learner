using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Error;

/// <summary>Two <c>Money</c> values of different currencies were combined (ADR-0001).</summary>
public sealed class CurrencyMismatch : DomainException
{
    public const string ErrorCode = "currency-mismatch";

    public Currency Expected { get; }

    public Currency Actual { get; }

    public CurrencyMismatch(Currency expected, Currency actual)
        : base($"Currency mismatch: expected {expected} but got {actual}")
    {
        Expected = expected;
        Actual = actual;
    }

    public override string Code => ErrorCode;
}
