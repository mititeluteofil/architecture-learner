package dev.architecturelearner.loanservicing.payments.application.port.in;

/** Resends the command of sagas whose reply is overdue, or fails them after the last resend (ADR-0023). */
public interface SweepTimedOutSagas {

    /** Returns how many sagas were resent or failed. */
    int sweep();
}
