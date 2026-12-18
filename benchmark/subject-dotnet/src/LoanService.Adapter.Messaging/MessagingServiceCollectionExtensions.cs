using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

public static class MessagingServiceCollectionExtensions
{
    internal const string BootstrapServersVariable = "KAFKA_BOOTSTRAP_SERVERS";
    internal const string DefaultBootstrapServers = "localhost:9092";

    /// <summary>
    /// Registers the producer, the relay, the janitor, the command listener, the topic initializer and their schedulers. Bootstrap supplies
    /// <see cref="IOutbox"/>, <see cref="IInbox"/>, <see cref="IReplyOutbox"/>, <see cref="ITransactionOperations"/> and
    /// <c>IApplyPayment</c> (and a <see cref="TimeProvider"/>).
    /// </summary>
    public static IServiceCollection AddLoanMessaging(this IServiceCollection services, IConfiguration configuration)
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
        services.AddSingleton<EventEnvelopeSerializer>();
        services.AddSingleton<OutboxRelay>();
        services.AddSingleton<OutboxJanitor>();
        services.AddSingleton<KafkaConsumerErrorHandler>(sp => new KafkaConsumerErrorHandler(
            sp.GetRequiredService<IProducer<string, string>>(),
            sp.GetRequiredService<ILogger<KafkaConsumerErrorHandler>>()));
        services.AddSingleton<ApplyPaymentCommandListener>();
        services.AddHostedService<KafkaTopicsInitializer>();
        services.AddHostedService<KafkaListenerService>();
        services.AddHostedService<OutboxRelayScheduler>();
        services.AddHostedService<OutboxJanitorScheduler>();
        return services;
    }

    /// <summary>infra/CONTRACT.md: <c>KAFKA_BOOTSTRAP_SERVERS</c>, <c>localhost:9092</c> when unset.</summary>
    internal static string BootstrapServers(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration[BootstrapServersVariable])
            ? DefaultBootstrapServers
            : configuration[BootstrapServersVariable]!;
}
