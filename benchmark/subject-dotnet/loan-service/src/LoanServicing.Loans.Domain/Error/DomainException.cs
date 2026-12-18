namespace LoanServicing.Loans.Domain.Error;

/// <summary>Closed root of all domain errors; Code is stable API (ADR-0007).</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string code, string message) : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
