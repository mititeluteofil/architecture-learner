namespace LoanServicing.PaymentsDomain.Error;

/// <summary>Root of the payments domain errors; each subtype has a stable code (ADR-0007, ADR-0014).</summary>
public abstract class DomainException : Exception
{
    private protected DomainException(string message) : base(message)
    {
    }

    /// <summary>Stable machine-readable code; part of the public API.</summary>
    public abstract string Code { get; }

    /// <summary>Names every subtype, so a third one breaks the build of each caller until it is handled.</summary>
    public abstract T Match<T>(Func<InvalidPayment, T> invalidPayment, Func<PaymentNotFound, T> paymentNotFound);
}
