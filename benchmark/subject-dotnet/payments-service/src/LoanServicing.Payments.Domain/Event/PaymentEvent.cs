using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Domain.Event;

/// <summary>Facts payments-service publishes on payment.events.v1. Closed: the private protected constructor keeps subtypes in this assembly.</summary>
public abstract record PaymentEvent
{
    private protected PaymentEvent(PaymentId paymentId, LoanId loanId, DateOnly on)
    {
        PaymentId = paymentId;
        LoanId = loanId;
        On = on;
    }

    public PaymentId PaymentId { get; }

    public LoanId LoanId { get; }

    public DateOnly On { get; }
}

/// <summary>The loan took the payment; Refunded is the excess that went back (zero for an exact payment).</summary>
public sealed record PaymentCompleted(PaymentId PaymentId, LoanId LoanId, Money Amount, Money Applied, Money Refunded, DateOnly On)
    : PaymentEvent(PaymentId, LoanId, On);

/// <summary>The loan refused the payment and all of it went back.</summary>
public sealed record PaymentRefunded(PaymentId PaymentId, LoanId LoanId, Money Refunded, RejectionReason Reason, DateOnly On)
    : PaymentEvent(PaymentId, LoanId, On);

/// <summary>The refund step finished: the money was sent back.</summary>
public sealed record RefundIssued(PaymentId PaymentId, LoanId LoanId, RefundId RefundId, Money Amount, RefundCause Cause, DateOnly On)
    : PaymentEvent(PaymentId, LoanId, On);

/// <summary>The saga gave up: no reply from loan-service after every resend. Needs a human (an alert is raised).</summary>
public sealed record PaymentFailed(PaymentId PaymentId, LoanId LoanId, string Reason, DateOnly On)
    : PaymentEvent(PaymentId, LoanId, On);
