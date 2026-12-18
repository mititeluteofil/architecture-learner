using LoanServicing.PaymentsAdapterMessaging;
using LoanServicing.PaymentsAdapterPersistence;
using LoanServicing.PaymentsAdapterWeb;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsApplication.Service;
using LoanServicing.PaymentsBootstrap.Alert;
using LoanServicing.PaymentsBootstrap.Refund;
using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// Wires the framework-free use-case services to the adapters. Each use case runs inside <see cref="TransactionBoundary"/>,
/// so a saga step, its facts and its outbox messages are one transaction (ADR-0020). The sweepers open their own
/// transactions, one per saga, through the boundary's <see cref="IUnitOfWork"/>.
/// </summary>
public static class UseCaseConfiguration
{
    public static IServiceCollection AddPaymentsUseCases(this IServiceCollection services)
    {
        services.AddPaymentsWebAdapter();
        services.AddPaymentsPersistenceAdapter(
            provider => DatabaseUrl.ConnectionString(provider.GetRequiredService<IConfiguration>()),
            provider => PaymentsSettings.IdempotencyTimeToLive(provider.GetRequiredService<IConfiguration>()));
        services.AddPaymentsMessagingAdapter(provider => PaymentsSettings.Messaging(provider.GetRequiredService<IConfiguration>()));
        services.AddHostedService<DatabaseMigrations>();
        services.AddHostedService<SweepScheduler>();
        services.AddHostedService<RefundScheduler>();
        services.AddSingleton<TransactionBoundary>();
        services.AddSingleton<IUnitOfWork>(p => p.GetRequiredService<TransactionBoundary>());
        services.AddSingleton<TimeProvider, UtcClock>();
        services.AddSingleton<IRefundGateway, LoggingRefundGateway>();
        services.AddSingleton<ISagaAlerts, MeterSagaAlerts>();
        services.AddSingleton(p => new PaymentsServices(
            p.GetRequiredService<ISagaRepository>(), p.GetRequiredService<IPaymentRepository>(),
            p.GetRequiredService<IRefundRepository>(), p.GetRequiredService<ILoanViews>(),
            p.GetRequiredService<IPaymentMessagePublisher>(), p.GetRequiredService<ISagaAlerts>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton<IReceivePayment>(p => new Receive(p.GetRequiredService<TransactionBoundary>(),
            p.GetRequiredService<PaymentsServices>().ReceivePayment()));
        services.AddSingleton<IGetPayment>(p => new Get(p.GetRequiredService<TransactionBoundary>(),
            p.GetRequiredService<PaymentsServices>().GetPayment()));
        services.AddSingleton<IHandleLoanReply>(p => new HandleReply(p.GetRequiredService<TransactionBoundary>(),
            p.GetRequiredService<PaymentsServices>().HandleLoanReply(p.GetRequiredService<IInbox>())));
        services.AddSingleton<IHandleLoanEvent>(p => new HandleEvent(p.GetRequiredService<TransactionBoundary>(),
            p.GetRequiredService<PaymentsServices>().HandleLoanEvent(p.GetRequiredService<IInbox>())));
        services.AddSingleton(p => p.GetRequiredService<PaymentsServices>().SweepSagas(p.GetRequiredService<TransactionBoundary>()));
        services.AddSingleton(p => p.GetRequiredService<PaymentsServices>().ProcessRefunds(
            p.GetRequiredService<IRefundGateway>(), p.GetRequiredService<TransactionBoundary>()));
        return services;
    }

    // Each decorator is `command => tx.Required(() => service.Execute(command))`.
    private sealed class Receive(TransactionBoundary tx, IReceivePayment service) : IReceivePayment
    {
        public IGetPayment.View Execute(IReceivePayment.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class Get(TransactionBoundary tx, IGetPayment service) : IGetPayment
    {
        public IGetPayment.View Execute(PaymentId id) => tx.Required(() => service.Execute(id));
    }

    private sealed class HandleReply(TransactionBoundary tx, IHandleLoanReply service) : IHandleLoanReply
    {
        public void Handle(IHandleLoanReply.Reply reply) => tx.Required<object?>(() =>
        {
            service.Handle(reply);
            return null;
        });
    }

    private sealed class HandleEvent(TransactionBoundary tx, IHandleLoanEvent service) : IHandleLoanEvent
    {
        public void Handle(IHandleLoanEvent.Command command) => tx.Required<object?>(() =>
        {
            service.Handle(command);
            return null;
        });
    }
}
