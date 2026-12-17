namespace LoanServicing.LoanDomain.Error;

/// <summary>Root of the domain error hierarchy (ADR-0007). Each subtype has a stable code.</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string message) : base(message)
    {
    }

    /// <summary>Stable machine-readable code; part of the public API.</summary>
    public abstract string Code { get; }
}
