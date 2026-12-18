using Confluent.Kafka;
using Confluent.Kafka.Admin;
using LoanServicing.Payments.Adapter.Messaging;
using LoanServicing.Payments.Application.Port.In;

namespace LoanServicing.Payments.Host;

/// <summary>
/// Runs the scheduled work on fixed delays (Spring's <c>@Scheduled(fixedDelay)</c>): the outbox relay, the saga
/// sweeper and the refund worker. Only registered when <c>Payments:Jobs:Enabled</c> is true. The topics are created
/// first; a missing broker is logged, not fatal.
/// </summary>
public sealed class JobsScheduler(OutboxRelay relay, ISweepSagas sweeper, IIssueRefunds refunds,
    IConfiguration configuration, ILogger<JobsScheduler> log) : BackgroundService
{
    private static readonly TimeSpan TopicRetry = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var relayDelay = Interval("Payments:Outbox:Relay:IntervalMs", 500);
        var sweeperDelay = Interval("Payments:Sweeper:IntervalMs", 30_000);
        var refundsDelay = Interval("Payments:Refunds:IntervalMs", 2_000);
        return Task.WhenAll(
            Task.Run(() => RelayLoop(relayDelay, stoppingToken), stoppingToken),
            Task.Run(() => Loop(sweeperDelay, Sweep, "sweeper", stoppingToken), stoppingToken),
            Task.Run(() => Loop(refundsDelay, IssueRefunds, "refund worker", stoppingToken), stoppingToken));
    }

    private void Sweep()
    {
        var acted = sweeper.Sweep();
        if (acted > 0)
        {
            log.LogInformation("Saga sweeper acted on {Count} saga(s)", acted);
        }
    }

    private void IssueRefunds()
    {
        var issued = refunds.IssuePending();
        if (issued > 0)
        {
            log.LogInformation("Refund worker issued {Count} refund(s)", issued);
        }
    }

    private async Task RelayLoop(TimeSpan delay, CancellationToken stoppingToken)
    {
        var topicsReady = false;
        var nextTopicAttempt = DateTimeOffset.MinValue;
        await Loop(delay, () =>
        {
            if (!topicsReady && DateTimeOffset.UtcNow >= nextTopicAttempt)
            {
                topicsReady = EnsureTopics();
                nextTopicAttempt = DateTimeOffset.UtcNow + TopicRetry;
            }

            relay.Poll();
        }, "relay", stoppingToken);
    }

    private async Task Loop(TimeSpan delay, Action work, string name, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                log.LogWarning("Payments {Name} run failed, it will run again: {Error}", name, e.Message);
            }

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private bool EnsureTopics()
    {
        var bootstrap = configuration["KAFKA_BOOTSTRAP_SERVERS"] ?? "localhost:9092";
        try
        {
            using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrap }).Build();
            admin.CreateTopicsAsync(KafkaTopics.All(),
                new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(10) }).GetAwaiter().GetResult();
            return true;
        }
        catch (CreateTopicsException e) when (e.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            return true;
        }
        catch (Exception e)
        {
            log.LogWarning("Could not create topics {Topics} on {Bootstrap}, will retry: {Error}",
                string.Join(", ", KafkaTopics.All().Select(t => t.Name)), bootstrap, e.Message);
            return false;
        }
    }

    private TimeSpan Interval(string key, int defaultMs) =>
        TimeSpan.FromMilliseconds(configuration.GetValue(key, defaultMs));
}
