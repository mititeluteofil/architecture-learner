package dev.architecturelearner.loanservicing.payments.domain.model;

/** Why loan-service refused to apply a payment (the reasons of PaymentRejectedByLoan). */
public enum RejectionReason {
    LOAN_CLOSED, CURRENCY_MISMATCH, NOT_FOUND
}
