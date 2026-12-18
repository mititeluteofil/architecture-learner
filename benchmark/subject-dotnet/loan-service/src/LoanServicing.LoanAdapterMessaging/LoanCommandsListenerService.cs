using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>
/// The .NET stand-in for <c>@KafkaListener(id = "loan-commands")</c>: one consumer in the group
/// <c>loan.messaging.commands.group-id</c> on <c>loan.commands.v1</c>, reading from the earliest offset. A record is
/// committed after it was handled or dead-lettered (<see cref="CommandErrorHandling"/>), never before.
/// </summary>
public sealed class LoanCommandsListenerService : BackgroundService
{
    private static readonly TimeSpan PollTimeout = TimeSpan.FromMilliseconds(300);

    private readonly IServiceProvider _services;
    private readonly MessagingSettings _settings;
    private readonly IProducer<string, string> _producer;
    private readonly ILogger<LoanCommandsListenerService> _log;

    public LoanCommandsListenerService(IServiceProvider services, MessagingSettings settings, IProducer<string, string> producer,
        ILogger<LoanCommandsListenerService> log)
    {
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
        var listener = _services.GetRequiredService<LoanCommandsListener>();
        var errors = new CommandErrorHandling(_producer, _settings.RetryInitialInterval, _settings.RetryMaxInterval,
            _settings.RetryAttempts, _log);
        var config = new ConsumerConfig
        {
            BootstrapServers = _settings.BootstrapServers,
            GroupId = _settings.CommandsGroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            AllowAutoCreateTopics = false,
        };
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(KafkaTopics.LoanCommands);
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
                    _log.LogWarning(e, "Consuming {Topic} failed", KafkaTopics.LoanCommands);
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    continue;
                }

                if (record is null)
                {
                    continue;
                }

                await errors.Handle(record, _settings.CommandsGroupId, listener.OnMessage, stoppingToken);
                consumer.Commit(record);
            }
        }
        finally
        {
            consumer.Close();
        }
    }
}
