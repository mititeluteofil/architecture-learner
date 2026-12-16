package dev.architecturelearner.loanservicing.loan.application.error;

import java.util.Objects;
import java.util.UUID;

/**
 * The loan was changed by someone else between loading and saving (ADR-0019). Not a {@code DomainException}:
 * it says nothing about the business rules, and callers retry it (ADR-0024) rather than reject the request.
 */
public final class ConcurrentModification extends RuntimeException {

    public static final String CODE = "concurrent-modification";

    private final UUID loanId;

    public ConcurrentModification(UUID loanId) {
        super("Loan " + loanId + " was modified concurrently; retry the request");
        this.loanId = Objects.requireNonNull(loanId, "loanId");
    }

    public UUID loanId() {
        return loanId;
    }

    public String code() {
        return CODE;
    }
}
