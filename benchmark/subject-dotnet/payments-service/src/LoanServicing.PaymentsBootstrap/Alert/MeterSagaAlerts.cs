using System.Diagnostics.Metrics;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsBootstrap.Alert;

/// <summary>The alert of ADR-0023 is the counter <c>payments.saga.failed</c> (tagged with the step), plus an error log.</summary>
public sealed class MeterSagaAlerts : ISagaAlerts
{
    public const string MeterName = "LoanServicing.Payments";
    public const string Metric = "payments.saga.failed";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Failed = Meter.CreateCounter<long>(Metric);

    private readonly ILogger<MeterSagaAlerts> _log;

    public MeterSagaAlerts(ILogger<MeterSagaAlerts> log)
    {
        _log = log;
    }

    public void SagaFailed(SagaId saga, PaymentId payment, Step step, string reason)
    {
        Failed.Add(1, new KeyValuePair<string, object?>("step", step.ToString()));
        _log.LogError("ALERT saga {Saga} of payment {Payment} failed at {Step}: {Reason}. The loan may have been credited; follow up.",
            saga.Value, payment.Value, step, reason);
    }
}
