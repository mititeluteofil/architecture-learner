using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>Everything payments-service says to others. Each call writes an outbox row in the caller's transaction (ADR-0020).</summary>
public interface IPaymentMessages
{
    /// <summary>The command for <c>loan.commands.v1</c>; a resend has the same <paramref name="commandId"/>.</summary>
    void ApplyPaymentToLoan(Guid sagaId, Guid commandId, Payment payment);

    void PaymentCompleted(Payment payment, Money applied, Money refunded);

    void PaymentRefunded(Payment payment, Money refunded, RejectionReason reason);

    void RefundIssued(Guid refundId, Payment payment, Money amount);
}
