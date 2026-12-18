using Confluent.Kafka;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>
/// Entry point for the host: <c>AddLoanMessagingAdapter</c> gives it the relay, the janitor and the command listener. The host must also register <see cref="IHandleApplyPaymentCommand"/>. Both services return at
/// once when <see cref="MessagingSettings.Enabled"/> is false, for tests and tools that run without a broker. The host
/// must register <see cref="IOutboxStore"/> and a <see cref="TimeProvider"/>.
/// </summary>
public static class MessagingAdapterExtensions
{
    public static IServiceCollection AddLoanMessagingAdapter(this IServiceCollection services, Func<IServiceProvider, MessagingSettings> settings)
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
            (Func<IOutboxStore.OutboxMessage, string>)KafkaTopics.TopicFor,
            provider.GetRequiredService<ILogger<OutboxRelay>>()));
        services.AddSingleton<OutboxJanitor>();
        // The host registers IHandleApplyPaymentCommand; the listener is built on first use.
        services.AddSingleton<LoanCommandsListener>();
        services.AddHostedService<OutboxRelayService>();
        services.AddHostedService<LoanCommandsListenerService>();
        services.AddHostedService<OutboxJanitorService>();
        return services;
    }
}
