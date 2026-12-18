using LoanServicing.Loans.Adapter.Messaging;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Application.Service;
using LoanServicing.Loans.Domain.Service;
using LoanServicing.Loans.Host.Adapter;
using LoanServicing.Loans.Host.Bridge;
using LoanServicing.Loans.Host.Transactional;

namespace LoanServicing.Loans.Host;

public static class UseCaseRegistration
{
    /// <summary>
    /// Wires the use-case services and the adapters. Each command runs in one transaction owned here, not in the
    /// domain or the services (ADR-0011): the repository save and the outbox insert commit together (ADR-0020).
    /// </summary>
    public static IServiceCollection AddLoanUseCases(this IServiceCollection services, string connectionString,
        string kafkaBootstrapServers)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(DelinquencyPolicy.Standard);
        services.AddSingleton<IExchangeRates, RejectingExchangeRates>();

        services.AddLoanPersistence(connectionString);
        services.AddLoanMessaging(kafkaBootstrapServers);

        // The bridges are the only place the adapters meet (ADR-0012).
        services.AddSingleton<IOutboxEventSerializer, EnvelopeOutboxEventSerializer>();
        services.AddSingleton<IOutboxSource, PostgresOutboxSource>();
        services.AddSingleton<ICommandInbox, PostgresCommandInbox>();
        services.AddSingleton<IReplyOutbox, PostgresReplyOutbox>();
        services.AddSingleton<ITransactionRunner, TransactionTemplateRunner>();
        services.AddSingleton<IIdempotencyStore, TableIdempotencyStore>();
        services.AddSingleton<ITransactionWrapper, TransactionTemplateWrapper>();

        services.AddSingleton<OriginateLoanService>();
        services.AddSingleton<ActivateLoanService>();
        services.AddSingleton<ApplyPaymentService>();
        services.AddSingleton<CloseLoanService>();
        services.AddSingleton<EvaluateDelinquencyService>();
        services.AddSingleton<IOriginateLoan>(p => new TransactionalOriginateLoan(
            p.GetRequiredService<OriginateLoanService>(), p.GetRequiredService<TransactionTemplate>()));
        services.AddSingleton<IGetLoan, GetLoanService>();
        services.AddSingleton<IActivateLoan>(p => new TransactionalActivateLoan(
            p.GetRequiredService<ActivateLoanService>(), p.GetRequiredService<TransactionTemplate>()));
        services.AddSingleton<IApplyPayment>(p => new TransactionalApplyPayment(
            p.GetRequiredService<ApplyPaymentService>(), p.GetRequiredService<TransactionTemplate>()));
        services.AddSingleton<ICloseLoan>(p => new TransactionalCloseLoan(
            p.GetRequiredService<CloseLoanService>(), p.GetRequiredService<TransactionTemplate>()));
        services.AddSingleton<IEvaluateDelinquency>(p => new TransactionalEvaluateDelinquency(
            p.GetRequiredService<EvaluateDelinquencyService>(), p.GetRequiredService<TransactionTemplate>()));
        return services;
    }
}
