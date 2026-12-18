namespace LoanServicing.Payments.Domain.Error;

/// <summary>Closed root of payments-service errors; Code is stable API, like the loan-service codes (ADR-0007).</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
