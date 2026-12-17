package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;
import java.util.UUID;

/** The loan a payment is for. Loans belong to loan-service; payments only holds the id (ADR-0022). */
public record LoanId(UUID value) {

    public LoanId {
        Objects.requireNonNull(value, "value");
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
