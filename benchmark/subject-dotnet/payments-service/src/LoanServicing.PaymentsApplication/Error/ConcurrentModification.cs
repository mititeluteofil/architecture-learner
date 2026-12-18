using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Error;

/// <summary>The saga was changed by someone else since it was loaded (ADR-0019); the work is retried, not rejected.</summary>
public sealed class ConcurrentModification : Exception
{
    public ConcurrentModification(SagaId id) : base("Saga " + id + " was modified concurrently")
    {
    }
}
