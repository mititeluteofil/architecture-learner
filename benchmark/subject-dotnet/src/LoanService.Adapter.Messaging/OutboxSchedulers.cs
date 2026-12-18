using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>Fixed-delay loop, like <c>@Scheduled(fixedDelay, initialDelay)</c>: the next run starts one interval after the last ended.</summary>
internal abstract class FixedDelayService(TimeSpan initialDelay, TimeSpan interval) : BackgroundService
{
    protected abstract void Run();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(initialDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Run(Run, CancellationToken.None);
                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}

/// <summary>Options <c>Loan:Outbox:Relay:{InitialDelay,Interval}</c> (default 0.5 s each), as TimeSpan text.</summary>
internal sealed class OutboxRelayScheduler(OutboxRelay relay, IConfiguration configuration)
    : FixedDelayService(
        OutboxSchedulers.Read(configuration, "Relay", "InitialDelay", TimeSpan.FromMilliseconds(500)),
        OutboxSchedulers.Read(configuration, "Relay", "Interval", TimeSpan.FromMilliseconds(500)))
{
    protected override void Run() => relay.ScheduledPoll();
}

/// <summary>Options <c>Loan:Outbox:Janitor:{InitialDelay,Interval}</c> (default 1 h each).</summary>
internal sealed class OutboxJanitorScheduler(OutboxJanitor janitor, IConfiguration configuration)
    : FixedDelayService(
        OutboxSchedulers.Read(configuration, "Janitor", "InitialDelay", TimeSpan.FromHours(1)),
        OutboxSchedulers.Read(configuration, "Janitor", "Interval", TimeSpan.FromHours(1)))
{
    protected override void Run() => janitor.ScheduledClean();
}

internal static class OutboxSchedulers
{
    internal static TimeSpan Read(IConfiguration configuration, string section, string name, TimeSpan fallback) =>
        configuration.GetSection($"Loan:Outbox:{section}").GetValue<TimeSpan?>(name) ?? fallback;
}
