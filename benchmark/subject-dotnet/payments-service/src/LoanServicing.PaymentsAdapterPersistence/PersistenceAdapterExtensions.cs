using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>Entry point for the host: <c>AddPaymentsPersistenceAdapter</c> gives it the SQL adapters. It needs a <see cref="TimeProvider"/>.</summary>
public static class PersistenceAdapterExtensions
{
    public static IServiceCollection AddPaymentsPersistenceAdapter(
        this IServiceCollection services,
        Func<IServiceProvider, string> connectionString,
        Func<IServiceProvider, TimeSpan> idempotencyTtl)
    {
        services.AddSingleton(provider => NpgsqlDataSource.Create(connectionString(provider)));
        services.AddSingleton<JdbcClient>();
        services.AddSingleton<TransactionTemplate>();
        services.AddSingleton<ITransactionRunner>(provider => provider.GetRequiredService<TransactionTemplate>());
        services.AddSingleton<IPaymentRepository, JdbcPaymentRepository>();
        services.AddSingleton<ISagaRepository, JdbcSagaRepository>();
        services.AddSingleton<IRefundRepository, JdbcRefundRepository>();
        services.AddSingleton<ILoanViews, JdbcLoanViews>();
        services.AddSingleton<IPaymentMessagePublisher, OutboxWriter>();
        services.AddSingleton<IOutboxStore, JdbcOutboxStore>();
        services.AddSingleton<IInbox, JdbcInbox>();
        services.AddSingleton<IIdempotencyStore>(provider => new JdbcIdempotencyStore(
            provider.GetRequiredService<JdbcClient>(),
            provider.GetRequiredService<TransactionTemplate>(),
            provider.GetRequiredService<TimeProvider>(),
            idempotencyTtl(provider)));
        return services;
    }
}
