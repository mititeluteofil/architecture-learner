package dev.architecturelearner.loanservicing.payments.application.port.in;

import java.util.Currency;
import java.util.UUID;

/**
 * Caches what loan-service tells on {@code loan.events.v1} in {@code loan_view} (ADR-0022): payments never reads
 * loan tables. {@code currency} is null for events that do not carry it.
 */
public interface TrackLoan {

    void handle(UUID messageId, LoanChange change);

    record LoanChange(UUID loanId, String state, Currency currency) {
    }
}
