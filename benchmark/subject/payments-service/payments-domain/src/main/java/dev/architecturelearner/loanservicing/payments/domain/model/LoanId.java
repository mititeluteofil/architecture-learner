package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** The loan a payment is for. Owned by loan-service; here it is only a reference (ADR-0022). */
public record LoanId(UUID value) {
    public LoanId {
        Objects.requireNonNull(value, "value");
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
