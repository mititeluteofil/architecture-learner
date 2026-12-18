using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Port.Out;

/// <summary>The outside world that gives money back. Must be idempotent per <c>refundId</c>; throws when it cannot refund.</summary>
public interface IRefundGateway
{
    void Issue(Guid refundId, Guid paymentId, Money amount);
}
