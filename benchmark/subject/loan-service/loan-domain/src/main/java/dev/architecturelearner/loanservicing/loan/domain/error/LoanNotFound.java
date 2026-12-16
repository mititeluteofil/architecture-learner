package dev.architecturelearner.loanservicing.loan.domain.error;

import java.util.Objects;
import java.util.UUID;

/** No loan exists for the given id. */
public final class LoanNotFound extends DomainException {

    public static final String CODE = "loan-not-found";

    private final UUID loanId;

    public LoanNotFound(UUID loanId) {
        super("Loan not found: " + loanId);
        this.loanId = Objects.requireNonNull(loanId, "loanId");
    }

    public UUID loanId() {
        return loanId;
    }

    @Override
    public String code() {
        return CODE;
    }
}
