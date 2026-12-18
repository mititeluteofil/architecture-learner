using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Application.Port.Out;

/// <summary>Sends money back to the payer. Idempotent by refund id: asking twice with the same id refunds once.</summary>
public interface IRefundGateway
{
    void Issue(RefundId id, PaymentId paymentId, Money amount);
}
