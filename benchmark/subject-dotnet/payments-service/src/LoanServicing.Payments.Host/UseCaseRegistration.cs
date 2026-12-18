using LoanServicing.Payments.Adapter.Messaging;
using LoanServicing.Payments.Adapter.Persistence;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Application.Service;
using LoanServicing.Payments.Domain.Saga;
using LoanServicing.Payments.Host.Adapter;
using LoanServicing.Payments.Host.Bridge;

namespace LoanServicing.Payments.Host;

public static class UseCaseRegistration
{
    /// <summary>
    /// Wires the use-case services and the adapters. Transactions are owned here, not in the domain or the services
    /// (ADR-0011): the saga row, the refund row and the outbox rows of a step commit together or not at all (ADR-0020).
    /// </summary>
    public static IServiceCollection AddPaymentsUseCases(this IServiceCollection services, string connectionString,
        string kafkaBootstrapServers, SagaPolicy policy)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(policy);

        // The bridges are the only place the adapters meet (ADR-0012).
        services.AddSingleton<IEnvelopeBuilder, EnvelopeBuilderBridge>();
        services.AddPaymentsPersistence(connectionString);
        services.AddPaymentsMessaging(kafkaBootstrapServers);
        services.AddSingleton<IOutboxSource, PostgresOutboxSource>();
        services.AddSingleton<IPaymentsInbox, PostgresPaymentsInbox>();
        services.AddSingleton<ITransactionRunner, TransactionTemplateRunner>();
        services.AddSingleton<IUnitOfWork, TransactionTemplateUnitOfWork>();

        services.AddSingleton<IRefundGateway, LoggingRefundGateway>();
        services.AddSingleton<ISagaAlerts, MetricsSagaAlerts>();

        services.AddSingleton<IReceivePayment>(p => new ReceivePaymentService(
            p.GetRequiredService<IPaymentRepository>(), p.GetRequiredService<ISagaRepository>(),
            p.GetRequiredService<IRefundRepository>(), p.GetRequiredService<ISagaMessages>(),
            p.GetRequiredService<ISagaAlerts>(), p.GetRequiredService<IUnitOfWork>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<SagaPolicy>()));
        services.AddSingleton<IGetPayment>(p => new GetPaymentService(
            p.GetRequiredService<IPaymentRepository>(), p.GetRequiredService<ISagaRepository>(),
            p.GetRequiredService<IRefundRepository>()));
        services.AddSingleton<IHandleLoanReply>(p => new HandleLoanReplyService(
            p.GetRequiredService<ISagaRepository>(), p.GetRequiredService<IPaymentRepository>(),
            p.GetRequiredService<IRefundRepository>(), p.GetRequiredService<ISagaMessages>(),
            p.GetRequiredService<ISagaAlerts>(), p.GetRequiredService<IUnitOfWork>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<SagaPolicy>()));
        services.AddSingleton<IRecordLoanEvent>(p => new RecordLoanEventService(
            p.GetRequiredService<ILoanViewRepository>()));
        services.AddSingleton<ISweepSagas>(p => new SweepSagasService(
            p.GetRequiredService<ISagaRepository>(), p.GetRequiredService<IPaymentRepository>(),
            p.GetRequiredService<IRefundRepository>(), p.GetRequiredService<ISagaMessages>(),
            p.GetRequiredService<ISagaAlerts>(), p.GetRequiredService<IUnitOfWork>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<SagaPolicy>()));
        services.AddSingleton<IIssueRefunds>(p => new IssueRefundsService(
            p.GetRequiredService<IRefundRepository>(), p.GetRequiredService<ISagaRepository>(),
            p.GetRequiredService<IPaymentRepository>(), p.GetRequiredService<ISagaMessages>(),
            p.GetRequiredService<IRefundGateway>(), p.GetRequiredService<ISagaAlerts>(),
            p.GetRequiredService<IUnitOfWork>(), p.GetRequiredService<TimeProvider>(),
            p.GetRequiredService<SagaPolicy>()));
        return services;
    }
}
