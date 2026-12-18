using Confluent.Kafka;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Entry point for the host: <c>AddPaymentsMessagingAdapter</c> gives it the relay, the janitor and the two listeners. The
/// host must also register <see cref="IHandleLoanReply"/>, <see cref="IHandleLoanEvent"/>, <see cref="IOutboxStore"/> and a
/// <see cref="TimeProvider"/>. Every service returns at once when <see cref="MessagingSettings.Enabled"/> is false, for
/// tests that run without a broker.
/// </summary>
public static class MessagingAdapterExtensions
{
    public static IServiceCollection AddPaymentsMessagingAdapter(this IServiceCollection services, Func<IServiceProvider, MessagingSettings> settings)
    {
        services.AddSingleton<MessagingSettings>(settings);
        // Built on first use, so a host with messaging disabled never opens a broker connection.
        // Murmur2Random maps a key to the same partition as the Java client; the librdkafka default does not.
        services.AddSingleton<IProducer<string, string>>(provider =>
            new ProducerBuilder<string, string>(new ProducerConfig
            {
                BootstrapServers = provider.GetRequiredService<MessagingSettings>().BootstrapServers,
                Acks = Acks.All,
                EnableIdempotence = true,
                Partitioner = Partitioner.Murmur2Random,
            }).Build());
        services.AddSingleton<IEventSender, KafkaEventSender>();
        services.AddSingleton<EventEnvelopeSerializer>();
        services.AddSingleton(provider => new OutboxRelay(
            provider.GetRequiredService<IOutboxStore>(),
            provider.GetRequiredService<IEventSender>(),
            provider.GetRequiredService<EventEnvelopeSerializer>(),
            (Func<IOutboxStore.OutboxMessage, string>)(message => KafkaTopics.TopicFor(message.EventType)),
            provider.GetRequiredService<ILogger<OutboxRelay>>()));
        services.AddSingleton<OutboxJanitor>();
        // The host registers the use cases; the listeners are built on first use.
        services.AddSingleton<LoanRepliesListener>();
        services.AddSingleton(provider => new LoanEventsListener(provider.GetRequiredService<IHandleLoanEvent>()));
        services.AddHostedService<OutboxRelayService>();
        services.AddHostedService<OutboxJanitorService>();
        services.AddSingleton<IHostedService>(provider => Listener(provider, "loan-replies", KafkaTopics.LoanReplies,
            p => p.GetRequiredService<LoanRepliesListener>().OnMessage));
        services.AddSingleton<IHostedService>(provider => Listener(provider, "loan-events", KafkaTopics.LoanEvents,
            p => p.GetRequiredService<LoanEventsListener>().OnMessage));
        return services;
    }

    private static KafkaListenerService Listener(IServiceProvider provider, string id, string topic, Func<IServiceProvider, Action<string>> handler) =>
        new(id, topic, handler, provider, provider.GetRequiredService<MessagingSettings>(),
            provider.GetRequiredService<IProducer<string, string>>(), provider.GetRequiredService<ILoggerFactory>().CreateLogger("Listener." + id));
}
