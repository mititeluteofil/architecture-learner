using System.Collections.Concurrent;
using System.Globalization;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Host.Adapter;

/// <summary>
/// The fake refund gateway: no real money moves (a payment provider is out of scope), it logs. Like a real one it is
/// idempotent by refund id, so the retries of the refund step never refund twice.
/// </summary>
public sealed class LoggingRefundGateway(ILogger<LoggingRefundGateway> log) : IRefundGateway
{
    private readonly ConcurrentDictionary<RefundId, byte> _issued = new();

    public void Issue(RefundId id, PaymentId paymentId, Money amount)
    {
        if (_issued.TryAdd(id, 0))
        {
            log.LogInformation("Refund {RefundId} issued: {Amount} {Currency} back to the payer of payment {PaymentId}",
                id, amount.Amount.ToString(CultureInfo.InvariantCulture), amount.Currency.Code, paymentId);
        }
        else
        {
            log.LogInformation("Refund {RefundId} was already issued, nothing to do", id);
        }
    }
}
