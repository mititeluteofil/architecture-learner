package dev.architecturelearner.loanservicing.payments.domain.model;

/** Why loan-service refused a payment; the values are those of {@code PaymentRejectedByLoan.reason}. */
public enum RejectionReason {
    /** The loan does not accept payments (draft, paid in full or closed). */
    LOAN_CLOSED,
    CURRENCY_MISMATCH,
    NOT_FOUND
}
