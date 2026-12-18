using System.Diagnostics.Metrics;
using LoanServicing.PaymentsService.Application.Port.Out;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>ADR-0023: a failed saga raises the <c>payments.saga.failed</c> counter, which is what gets alerted on.</summary>
internal sealed class MeterSagaAlerts : ISagaAlerts
{
    internal const string MeterName = "PaymentsService";
    internal const string Metric = "payments.saga.failed";

    private readonly Counter<long> _failed;
    private readonly ILogger<MeterSagaAlerts> _log;

    public MeterSagaAlerts(IMeterFactory meters, ILogger<MeterSagaAlerts> log)
    {
        _failed = meters.Create(MeterName).CreateCounter<long>(Metric, description: "Allocation sagas that ended Failed");
        _log = log;
    }

    public void SagaFailed(Guid sagaId, Guid paymentId, string cause)
    {
        _failed.Add(1);
        _log.LogError("ALERT saga {SagaId} of payment {PaymentId} failed: {Cause}", sagaId, paymentId, cause);
    }
}
