package dev.architecturelearner.loanservicing.payments.domain.model;

/** EXCESS: the part of an overpayment the loan could not take. REJECTED: the whole payment was refused. */
public enum RefundCause {
    EXCESS, REJECTED
}
