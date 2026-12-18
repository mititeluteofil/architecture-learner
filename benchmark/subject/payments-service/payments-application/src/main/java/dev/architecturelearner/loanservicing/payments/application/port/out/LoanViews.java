package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;

import java.util.Currency;
import java.util.Optional;

/** The local {@code loan_view} (ADR-0022): a cache of loan currency and state, filled from loan events. */
public interface LoanViews {

    Optional<LoanView> find(LoanId loanId);

    /** Inserts the loan, or updates its state (and its currency if {@code currency} is not null). */
    boolean upsert(LoanId loanId, Currency currency, String state);

    record LoanView(LoanId loanId, Currency currency, String state) {}
}
