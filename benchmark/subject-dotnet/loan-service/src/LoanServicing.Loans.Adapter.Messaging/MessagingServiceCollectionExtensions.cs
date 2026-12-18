using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.Loans.Adapter.Messaging;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the serializer, relay, janitor and command listener. The producer is created on first use, so an
    /// app that never relays does not try to reach a broker. The host supplies <see cref="IOutboxSource"/>,
    /// <see cref="ICommandInbox"/>, <see cref="IReplyOutbox"/>, <see cref="ITransactionRunner"/>, the
    /// <c>IApplyPayment</c> use case, <see cref="TimeProvider"/> and logging.
    /// </summary>
    public static IServiceCollection AddLoanMessaging(this IServiceCollection services, string bootstrapServers)
    {
        services.AddSingleton<EventEnvelopeSerializer>();
        services.AddSingleton(_ => KafkaProducers.Create(bootstrapServers));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<OutboxRelay>(provider,
            TimeSpan.FromSeconds(10)));
        services.AddSingleton<OutboxJanitor>();
        services.AddSingleton<LoanCommandListener>();
        return services;
    }
}
