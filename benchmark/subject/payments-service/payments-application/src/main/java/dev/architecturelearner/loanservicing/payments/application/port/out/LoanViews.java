package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.Currency;
import java.util.Optional;
import java.util.UUID;

/** payments-service's own copy of what it knows about loans (ADR-0022). */
public interface LoanViews {

    record LoanView(UUID loanId, Currency currency, String state) {
    }

    /** Inserts or updates the loan's state; a null {@code currency} keeps the known one. */
    void upsert(UUID loanId, String state, Currency currency);

    Optional<LoanView> find(UUID loanId);
}
