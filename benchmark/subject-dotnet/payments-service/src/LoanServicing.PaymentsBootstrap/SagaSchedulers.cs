using LoanServicing.PaymentsApplication.Port.In;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// Drives the saga's timers (ADR-0023): the sweeper resends commands the loan did not answer, the refund worker makes
/// the refunds that are due. Each runs with a fixed delay after the previous run (Spring's <c>fixedDelay</c>), logs a
/// failure and goes on. Switched off by <c>payments.sagas.scheduling.enabled=false</c>.
/// </summary>
internal abstract class SagaScheduler : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger _log;
    private readonly string _intervalKey;
    private readonly string _defaultInterval;
    private readonly string _failure;

    protected SagaScheduler(IConfiguration configuration, ILogger log, string intervalKey, string defaultInterval, string failure)
    {
        _configuration = configuration;
        _log = log;
        _intervalKey = intervalKey;
        _defaultInterval = defaultInterval;
        _failure = failure;
    }

    protected abstract void Run();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The work is blocking; do not hold up the start of the host.
        await Task.Yield();
        if (!PaymentsSettings.Flag(_configuration, PaymentsSettings.SchedulingEnabled, true))
        {
            return;
        }

        TimeSpan interval = PaymentsSettings.Duration(_configuration, _intervalKey, _defaultInterval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                Run();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _log.LogWarning(e, "{Failure}", _failure);
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}

internal sealed class SweepScheduler(ISweepSagas sweepSagas, IConfiguration configuration, ILogger<SweepScheduler> log)
    : SagaScheduler(configuration, log, PaymentsSettings.SweepInterval, "PT15S", "Saga sweep failed; it will run again")
{
    protected override void Run() => sweepSagas.Sweep();
}

internal sealed class RefundScheduler(IProcessRefunds processRefunds, IConfiguration configuration, ILogger<RefundScheduler> log)
    : SagaScheduler(configuration, log, PaymentsSettings.RefundInterval, "PT1S", "Refund run failed; it will run again")
{
    protected override void Run() => processRefunds.Process();
}
