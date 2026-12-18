using System.Diagnostics.Metrics;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Host.Adapter;

/// <summary>The alert for a failed saga: an error log line and the <c>payments.saga.failed</c> counter to alert on.</summary>
public sealed class MetricsSagaAlerts : ISagaAlerts
{
    public const string MeterName = "LoanServicing.Payments";
    public const string Metric = "payments.saga.failed";

    private readonly Counter<long> _failed;
    private readonly ILogger<MetricsSagaAlerts> _log;

    public MetricsSagaAlerts(IMeterFactory meters, ILogger<MetricsSagaAlerts> log)
    {
        _log = log;
        _failed = meters.Create(MeterName)
            .CreateCounter<long>(Metric, description: "Payment sagas that gave up waiting for loan-service");
    }

    public void SagaFailed(SagaId sagaId, PaymentId paymentId, string reason)
    {
        _failed.Add(1);
        _log.LogError("ALERT payment saga {SagaId} for payment {PaymentId} failed: {Reason}", sagaId, paymentId, reason);
    }
}
