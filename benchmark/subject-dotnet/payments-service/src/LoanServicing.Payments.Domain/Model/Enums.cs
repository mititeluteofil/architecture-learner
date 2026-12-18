#pragma warning disable CA1707 // UPPER_SNAKE names are the wire and database values

namespace LoanServicing.Payments.Domain.Model;

/// <summary>EXCESS: the part of an overpayment the loan could not take. REJECTED: the whole payment was refused.</summary>
public enum RefundCause
{
    EXCESS,
    REJECTED,
}

public enum RefundStatus
{
    PENDING,
    ISSUED,
}

/// <summary>Why loan-service refused to apply a payment (the reasons of PaymentRejectedByLoan).</summary>
public enum RejectionReason
{
    LOAN_CLOSED,
    CURRENCY_MISMATCH,
    NOT_FOUND,
}
