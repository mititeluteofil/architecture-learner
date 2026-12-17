package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;

import java.time.Instant;

/** Keeps the local loan_view up to date from loan.events.v1; it never leads to a command. */
public interface RecordLoanEvent {

    /** {@code currency} is null for events that do not carry it. */
    record Notice(LoanId loanId, String currency, String state, Instant at) {}

    void record(Notice notice);
}
