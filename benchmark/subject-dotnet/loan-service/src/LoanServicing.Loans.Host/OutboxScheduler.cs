using Confluent.Kafka;
using Confluent.Kafka.Admin;
using LoanServicing.Loans.Adapter.Messaging;

namespace LoanServicing.Loans.Host;

/// <summary>
/// Runs the outbox relay and janitor on fixed delays (Spring's <c>@Scheduled(fixedDelay)</c>). Only registered when
/// <c>Loan:Outbox:Relay:Enabled</c> is true. The topic is created first; a missing broker is logged, not fatal.
/// </summary>
public sealed class OutboxScheduler(OutboxRelay relay, OutboxJanitor janitor, IConfiguration configuration,
    ILogger<OutboxScheduler> log) : BackgroundService
{
    private static readonly TimeSpan TopicRetry = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var relayDelay = Interval("Loan:Outbox:Relay:IntervalMs", 500);
        var janitorDelay = Interval("Loan:Outbox:Janitor:IntervalMs", 3_600_000);
        return Task.WhenAll(
            Task.Run(() => RelayLoop(relayDelay, stoppingToken), stoppingToken),
            Task.Run(() => Loop(janitorDelay, () => janitor.Purge(), "janitor", stoppingToken), stoppingToken));
    }

    private async Task RelayLoop(TimeSpan delay, CancellationToken stoppingToken)
    {
        var topicReady = false;
        var nextTopicAttempt = DateTimeOffset.MinValue;
        await Loop(delay, () =>
        {
            if (!topicReady && DateTimeOffset.UtcNow >= nextTopicAttempt)
            {
                topicReady = EnsureTopic();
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
                log.LogWarning("Outbox {Name} run failed, it will run again: {Error}", name, e.Message);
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

    private bool EnsureTopic()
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
