package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;

import java.util.Currency;
import java.util.UUID;

/**
 * Caches what {@code loan.events.v1} says about a loan: its currency and state (ADR-0022). Only a cache: a payment
 * is never decided from it. {@code currency} is null except on {@code LoanOriginated}.
 */
public interface HandleLoanEvent {

    void handle(Command command);

    record Command(UUID messageId, LoanId loanId, String state, Currency currency) {}
}
