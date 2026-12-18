using LoanServicing.PaymentsService.Application.Port.In;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// The two background workers of the saga: the sweeper that resends overdue commands (ADR-0023) and the refund
/// worker. Each run is one use-case call, which is its own transaction; a failed run is retried at the next tick.
/// </summary>
public sealed class SagaScheduler(ISweepTimedOutSagas sweeper, IIssueRequestedRefunds refundWorker, ILogger<SagaScheduler> log)
{
    internal void Sweep()
    {
        try
        {
            var handled = sweeper.Sweep();
            if (handled > 0)
            {
                log.LogInformation("Saga sweeper resent or failed {Handled} sagas", handled);
            }
        }
        catch (Exception e)
        {
            log.LogWarning("Saga sweep failed: {Error}", e.ToString());
        }
    }

    internal void IssueRefunds()
    {
        try
        {
            var issued = refundWorker.Issue();
            if (issued > 0)
            {
                log.LogInformation("Refund worker issued {Issued} refunds", issued);
            }
        }
        catch (Exception e)
        {
            log.LogWarning("Refund run failed: {Error}", e.ToString());
        }
    }
}

/// <summary>Options <c>Payments:Saga:{SweepInitialDelay,SweepInterval}</c> (default 30 s each), as TimeSpan text.</summary>
internal sealed class SagaSweepScheduler(SagaScheduler scheduler, IConfiguration configuration)
    : FixedDelayService(
        Schedulers.Read(configuration, "Payments:Saga", "SweepInitialDelay", TimeSpan.FromSeconds(30)),
        Schedulers.Read(configuration, "Payments:Saga", "SweepInterval", TimeSpan.FromSeconds(30)))
{
    protected override void Run() => scheduler.Sweep();
}

/// <summary>Options <c>Payments:Refunds:{InitialDelay,Interval}</c> (default 5 s each).</summary>
internal sealed class RefundScheduler(SagaScheduler scheduler, IConfiguration configuration)
    : FixedDelayService(
        Schedulers.Read(configuration, "Payments:Refunds", "InitialDelay", TimeSpan.FromSeconds(5)),
        Schedulers.Read(configuration, "Payments:Refunds", "Interval", TimeSpan.FromSeconds(5)))
{
    protected override void Run() => scheduler.IssueRefunds();
}
