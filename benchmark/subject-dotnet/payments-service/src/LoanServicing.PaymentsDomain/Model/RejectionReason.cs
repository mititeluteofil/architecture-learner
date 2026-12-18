namespace LoanServicing.PaymentsDomain.Model;

/// <summary>Why the loan refused a payment (ADR-0023). Names are the wire values.</summary>
public enum RejectionReason
{
    LOAN_CLOSED,
    CURRENCY_MISMATCH,
    NOT_FOUND,
}
