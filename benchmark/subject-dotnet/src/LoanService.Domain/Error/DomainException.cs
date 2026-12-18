namespace LoanServicing.LoanService.Domain.Error;

/// <summary>Root of the domain errors (ADR-0007). The <see cref="Code"/> strings are stable API.</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string message) : base(message)
    {
    }

    /// <summary>Stable, machine-readable error code.</summary>
    public abstract string Code { get; }
}
