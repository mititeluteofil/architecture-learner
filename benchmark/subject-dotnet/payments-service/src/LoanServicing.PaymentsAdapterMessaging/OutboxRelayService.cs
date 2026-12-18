using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Runs <see cref="OutboxRelay"/> with a fixed delay between runs (Spring's <c>@Scheduled(fixedDelay)</c>), the first run at
/// once. The topic is created first: a send to a missing topic would make the broker create it with one partition.
/// </summary>
public sealed class OutboxRelayService : BackgroundService
{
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
        await TopicAdmin.Ensure(_settings, KafkaTopics.All(), _log, stoppingToken);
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
}
