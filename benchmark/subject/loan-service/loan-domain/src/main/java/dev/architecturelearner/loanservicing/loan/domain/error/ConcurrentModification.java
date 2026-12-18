package dev.architecturelearner.loanservicing.loan.domain.error;

/** The loan changed since it was read; the optimistic-lock version check failed (ADR-0019). */
public final class ConcurrentModification extends DomainException {
    public ConcurrentModification(String loanId, long expectedVersion) {
        super("concurrent-modification",
            "Loan " + loanId + " was modified concurrently (expected version " + expectedVersion + ")");
    }
}
