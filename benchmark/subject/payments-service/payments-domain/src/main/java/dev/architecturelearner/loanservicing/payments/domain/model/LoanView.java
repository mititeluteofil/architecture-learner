package dev.architecturelearner.loanservicing.payments.domain.model;

import java.time.Instant;
import java.util.Objects;

/** What payments-service knows about a loan, learned from loan.events.v1 (ADR-0022). Currency is null until seen. */
public record LoanView(LoanId loanId, String currency, String state, Instant updatedAt) {
    public LoanView {
        Objects.requireNonNull(loanId, "loanId");
        Objects.requireNonNull(state, "state");
        Objects.requireNonNull(updatedAt, "updatedAt");
    }
}
