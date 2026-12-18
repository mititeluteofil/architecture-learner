using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// The .NET stand-in for <c>@KafkaListener(id = ..., topics = ...)</c>: one consumer in the group
/// <c>payments.messaging.group-id</c> on one topic, reading from the earliest offset. A record is committed after it
/// was handled or dead-lettered (<see cref="ConsumerErrorHandling"/>), never before. One instance per listener id
/// (<c>loan-replies</c>, <c>loan-events</c>).
/// </summary>
public sealed class KafkaListenerService : BackgroundService
{
    private static readonly TimeSpan PollTimeout = TimeSpan.FromMilliseconds(300);

    private readonly string _id;
    private readonly string _topic;
    private readonly Func<IServiceProvider, Action<string>> _handler;
    private readonly IServiceProvider _services;
    private readonly MessagingSettings _settings;
    private readonly IProducer<string, string> _producer;
    private readonly ILogger _log;

    internal KafkaListenerService(string id, string topic, Func<IServiceProvider, Action<string>> handler, IServiceProvider services,
        MessagingSettings settings, IProducer<string, string> producer, ILogger log)
    {
        _id = id;
        _topic = topic;
        _handler = handler;
        _services = services;
        _settings = settings;
        _producer = producer;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.Enabled || !_settings.ListenerAutoStartup)
        {
            return;
        }

        await Task.Yield();
        try
        {
            await TopicAdmin.Ensure(_settings, KafkaTopics.All(), _log, stoppingToken);
            await Consume(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }
    }

    private async Task Consume(CancellationToken stoppingToken)
    {
        Action<string> handler = _handler(_services);
        var errors = new ConsumerErrorHandling(_producer, _settings.RetryInitialInterval, _settings.RetryMaxInterval,
            _settings.RetryAttempts, _log);
        var config = new ConsumerConfig
        {
            BootstrapServers = _settings.BootstrapServers,
            GroupId = _settings.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = false,
        };
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(_topic);
        _log.LogInformation("Listener {Id} subscribed to {Topic} in group {Group}", _id, _topic, _settings.GroupId);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? record;
                try
                {
                    record = consumer.Consume(PollTimeout);
                }
                catch (ConsumeException e)
                {
                    // The topic may not exist yet, or the broker is away: keep polling.
                    _log.LogWarning(e, "Consuming {Topic} failed", _topic);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    continue;
                }

                if (record is null)
                {
                    continue;
                }

                await errors.Handle(record, _settings.GroupId, handler, stoppingToken);
                consumer.Commit(record);
            }
        }
        finally
        {
            consumer.Close();
        }
    }
}
