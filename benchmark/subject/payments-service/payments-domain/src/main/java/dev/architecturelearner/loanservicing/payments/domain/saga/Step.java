package dev.architecturelearner.loanservicing.payments.domain.saga;

/** The saga's current step; it is stored in {@code payment_sagas.step} and names the command it sends. */
public enum Step { APPLY_TO_LOAN, REFUND_EXCESS, REFUND_FULL, DONE }
