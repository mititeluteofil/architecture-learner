package dev.architecturelearner.loanservicing.payments.application.port.in;

/** The saga sweeper's job: acts on sagas whose deadline passed (resend, or give up). */
public interface SweepSagas {

    /** Returns how many sagas were acted on. */
    int sweep();
}
