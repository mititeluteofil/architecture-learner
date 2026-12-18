using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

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

/// <summary>Options <c>Payments:Outbox:Relay:{InitialDelay,Interval}</c> (default 0.5 s each), as TimeSpan text.</summary>
internal sealed class OutboxRelayScheduler(OutboxRelay relay, IConfiguration configuration)
    : FixedDelayService(
        Schedulers.Read(configuration, "Payments:Outbox:Relay", "InitialDelay", TimeSpan.FromMilliseconds(500)),
        Schedulers.Read(configuration, "Payments:Outbox:Relay", "Interval", TimeSpan.FromMilliseconds(500)))
{
    protected override void Run() => relay.ScheduledPoll();
}

/// <summary>Options <c>Payments:Outbox:Janitor:{InitialDelay,Interval}</c> (default 1 h each).</summary>
internal sealed class OutboxJanitorScheduler(OutboxJanitor janitor, IConfiguration configuration)
    : FixedDelayService(
        Schedulers.Read(configuration, "Payments:Outbox:Janitor", "InitialDelay", TimeSpan.FromHours(1)),
        Schedulers.Read(configuration, "Payments:Outbox:Janitor", "Interval", TimeSpan.FromHours(1)))
{
    protected override void Run() => janitor.ScheduledClean();
}

internal static class Schedulers
{
    internal static TimeSpan Read(IConfiguration configuration, string section, string name, TimeSpan fallback) =>
        configuration.GetSection(section).GetValue<TimeSpan?>(name) ?? fallback;
}
