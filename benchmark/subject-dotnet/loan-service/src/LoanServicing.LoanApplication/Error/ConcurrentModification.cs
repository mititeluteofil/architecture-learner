using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Error;

/// <summary>
/// The loan was changed by someone else since it was loaded (ADR-0019). Not a domain error: the request was valid,
/// so it is retried or answered with 409 rather than rejected (ADR-0007).
/// </summary>
public sealed class ConcurrentModification : Exception
{
    public ConcurrentModification(LoanId id) : base("Loan " + id + " was modified concurrently")
    {
    }
}
