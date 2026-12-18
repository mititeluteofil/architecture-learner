namespace LoanServicing.Loans.Domain.Error;

/// <summary>The loan was changed by someone else since it was read (optimistic lock, ADR-0019).</summary>
public sealed class ConcurrentModification(string loanId, long expectedVersion)
    : DomainException("concurrent-modification",
        $"Loan {loanId} was modified concurrently (expected version {expectedVersion})")
{
    public string LoanId { get; } = loanId;

    public long ExpectedVersion { get; } = expectedVersion;
}
