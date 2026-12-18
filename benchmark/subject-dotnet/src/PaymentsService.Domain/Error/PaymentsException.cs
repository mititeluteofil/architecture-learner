namespace LoanServicing.PaymentsService.Domain.Error;

/// <summary>Root of the payments domain errors; the <see cref="Code"/> strings are stable API (like ADR-0007 in loan-service).</summary>
public abstract class PaymentsException : Exception
{
    private protected PaymentsException(string message) : base(message)
    {
    }

    /// <summary>Stable, machine-readable error code.</summary>
    public abstract string Code { get; }
}
