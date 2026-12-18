package dev.architecturelearner.loanservicing.loan.application.error;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;

/**
 * The loan was changed by someone else since it was loaded (ADR-0019). Not a domain error: the request was valid,
 * so it is retried or answered with 409 rather than rejected (ADR-0007).
 */
public final class ConcurrentModification extends RuntimeException {

    public ConcurrentModification(LoanId id) {
        super("Loan " + id + " was modified concurrently");
    }
}
