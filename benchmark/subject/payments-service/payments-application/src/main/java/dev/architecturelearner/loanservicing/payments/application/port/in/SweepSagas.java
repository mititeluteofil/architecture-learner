package dev.architecturelearner.loanservicing.payments.application.port.in;

/**
 * The saga sweeper (ADR-0023): every saga that has waited for the loan past its deadline gets a resend with the same
 * commandId, or fails after the last resend. Each saga is handled in its own transaction.
 */
public interface SweepSagas {

    /** Returns how many sagas were handled. */
    int sweep();
}
