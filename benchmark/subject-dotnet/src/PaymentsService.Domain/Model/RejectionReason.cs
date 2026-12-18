namespace LoanServicing.PaymentsService.Domain.Model;

/// <summary>Why loan-service refused a payment; the values are those of <c>PaymentRejectedByLoan.reason</c>.</summary>
public enum RejectionReason
{
    /// <summary>The loan does not accept payments (draft, paid in full or closed).</summary>
    LOAN_CLOSED,
    CURRENCY_MISMATCH,
    NOT_FOUND,
}
