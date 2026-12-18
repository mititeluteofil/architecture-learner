using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.Payments.Adapter.Messaging;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the envelope builder, relay and the two listeners. The producer is created on first use, so an
    /// app that never relays does not try to reach a broker. The host supplies <see cref="IOutboxSource"/>,
    /// <see cref="IPaymentsInbox"/>, <see cref="ITransactionRunner"/>, the <c>IHandleLoanReply</c> and
    /// <c>IRecordLoanEvent</c> use cases, <see cref="TimeProvider"/> and logging.
    /// </summary>
    public static IServiceCollection AddPaymentsMessaging(this IServiceCollection services, string bootstrapServers)
    {
        services.AddSingleton<PaymentsEnvelopes>();
        services.AddSingleton(_ => KafkaProducers.Create(bootstrapServers));
        services.AddSingleton(provider => ActivatorUtilities.CreateInstance<OutboxRelay>(provider,
            TimeSpan.FromSeconds(10)));
        services.AddSingleton<LoanReplyListener>();
        services.AddSingleton<LoanEventListener>();
        return services;
    }
}
