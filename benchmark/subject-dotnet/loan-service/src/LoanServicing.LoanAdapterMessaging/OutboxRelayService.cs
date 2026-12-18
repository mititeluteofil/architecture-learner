using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>
/// Runs <see cref="OutboxRelay"/> with a fixed delay between runs (Spring's <c>@Scheduled(fixedDelay)</c>), the first run at
/// once. The topic is created first: a send to a missing topic would make the broker create it with one partition.
/// </summary>
public sealed class OutboxRelayService : BackgroundService
{
    private const int TopicAttempts = 5;

    private readonly IServiceProvider _services;
    private readonly MessagingSettings _settings;
    private readonly ILogger<OutboxRelayService> _log;

    public OutboxRelayService(IServiceProvider services, MessagingSettings settings, ILogger<OutboxRelayService> log)
    {
        _services = services;
        _settings = settings;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        await Task.Yield();
        await EnsureTopic(stoppingToken);
        var relay = _services.GetRequiredService<OutboxRelay>();
        while (!stoppingToken.IsCancellationRequested)
        {
            relay.Relay();
            try
            {
                await Task.Delay(_settings.RelayInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task EnsureTopic(CancellationToken stoppingToken)
    {
        using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = _settings.BootstrapServers }).Build();
        for (int attempt = 1; attempt <= TopicAttempts && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await admin.CreateTopicsAsync([KafkaTopics.LoanEventsTopic()]);
                return;
            }
            catch (CreateTopicsException e) when (e.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
            {
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                _log.LogWarning(e, "Could not create topic {Topic} (attempt {Attempt} of {Max})", KafkaTopics.LoanEvents, attempt, TopicAttempts);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }
}
