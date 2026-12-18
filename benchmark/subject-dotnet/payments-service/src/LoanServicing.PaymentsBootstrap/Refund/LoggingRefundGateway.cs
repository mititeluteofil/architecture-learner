using System.Globalization;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsBootstrap.Refund;

/// <summary>There is no payment provider in this subject (out of scope in P6): a refund is only logged, and always works.</summary>
public sealed class LoggingRefundGateway : IRefundGateway
{
    private readonly ILogger<LoggingRefundGateway> _log;

    public LoggingRefundGateway(ILogger<LoggingRefundGateway> log)
    {
        _log = log;
    }

    public void Refund(PaymentsDomain.Model.Refund refund)
    {
        _log.LogInformation("Refunded {Amount} {Currency} of payment {Payment} (refund {Refund}, {Reason})",
            refund.Amount.Amount.ToString(CultureInfo.InvariantCulture), refund.Amount.Currency.CurrencyCode,
            refund.PaymentId.Value, refund.Id.Value, refund.Reason);
    }
}
