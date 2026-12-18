using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>The fake gateway of the spec: there is no real payment provider, so a refund is only logged. Idempotent by nature.</summary>
internal sealed class LoggingRefundGateway(ILogger<LoggingRefundGateway> log) : IRefundGateway
{
    public void Issue(Guid refundId, Guid paymentId, Money amount) =>
        log.LogInformation("Refund {RefundId} of {Amount} issued for payment {PaymentId}", refundId, amount, paymentId);
}
