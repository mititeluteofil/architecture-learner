using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

public static class MessagingServiceCollectionExtensions
{
    internal const string BootstrapServersVariable = "KAFKA_BOOTSTRAP_SERVERS";
    internal const string DefaultBootstrapServers = "localhost:9092";

    /// <summary>
    /// Registers the producer, the relay, the janitor, the two listeners with their Kafka consumers, the saga
    /// schedulers and the topic initializer. Bootstrap supplies <see cref="IOutbox"/>, <see cref="ITransactionOperations"/>,
    /// <c>ITrackLoan</c>, <c>IHandleLoanReply</c>, <c>ISweepTimedOutSagas</c>, <c>IIssueRequestedRefunds</c> (and a <see cref="TimeProvider"/>).
    /// </summary>
    public static IServiceCollection AddPaymentsMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // ADR-0020: the relay waits for the ack of every send, and a retried send must not duplicate or reorder.
        services.AddSingleton<IProducer<string, string>>(sp => new ProducerBuilder<string, string>(new ProducerConfig
        {
            // Read when the producer is first needed, after every configuration source has been added.
            BootstrapServers = BootstrapServers(sp.GetRequiredService<IConfiguration>()),
            Acks = Acks.All,
            EnableIdempotence = true,
            MaxInFlight = 5,
        }).Build());
        services.AddSingleton<EnvelopeSerializer>();
        services.AddSingleton<OutboxRelay>();
        services.AddSingleton<OutboxJanitor>();
        services.AddSingleton<SagaScheduler>();
        services.AddSingleton<LoanEventsListener>();
        services.AddSingleton<LoanRepliesListener>();
        services.AddSingleton<KafkaConsumerErrorHandler>(sp => new KafkaConsumerErrorHandler(
            sp.GetRequiredService<IProducer<string, string>>(),
            sp.GetRequiredService<ILogger<KafkaConsumerErrorHandler>>()));
        services.AddHostedService<KafkaTopicsInitializer>();
        services.AddSingleton<IHostedService>(sp => new KafkaListenerService(
            KafkaTopics.LoanEvents,
            sp.GetRequiredService<LoanEventsListener>().OnMessage,
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<KafkaConsumerErrorHandler>(),
            sp.GetRequiredService<ILogger<KafkaListenerService>>()));
        services.AddSingleton<IHostedService>(sp => new KafkaListenerService(
            KafkaTopics.LoanReplies,
            sp.GetRequiredService<LoanRepliesListener>().OnMessage,
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<KafkaConsumerErrorHandler>(),
            sp.GetRequiredService<ILogger<KafkaListenerService>>()));
        services.AddHostedService<OutboxRelayScheduler>();
        services.AddHostedService<OutboxJanitorScheduler>();
        services.AddHostedService<SagaSweepScheduler>();
        services.AddHostedService<RefundScheduler>();
        return services;
    }

    /// <summary>infra/CONTRACT.md: <c>KAFKA_BOOTSTRAP_SERVERS</c>, <c>localhost:9092</c> when unset.</summary>
    internal static string BootstrapServers(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration[BootstrapServersVariable])
            ? DefaultBootstrapServers
            : configuration[BootstrapServersVariable]!;
}
