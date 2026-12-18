using LoanServicing.LoanApplication.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>Entry point for the host: <c>AddLoanPersistenceAdapter</c> gives it the SQL adapters. It needs a <see cref="TimeProvider"/>.</summary>
public static class PersistenceAdapterExtensions
{
    public static IServiceCollection AddLoanPersistenceAdapter(
        this IServiceCollection services,
        Func<IServiceProvider, string> connectionString,
        Func<IServiceProvider, TimeSpan> idempotencyTtl)
    {
        services.AddSingleton(provider => NpgsqlDataSource.Create(connectionString(provider)));
        services.AddSingleton<JdbcClient>();
        services.AddSingleton<TransactionTemplate>();
        services.AddSingleton<ITransactionRunner>(provider => provider.GetRequiredService<TransactionTemplate>());
        services.AddSingleton<ILoanRepository, JdbcLoanRepository>();
        services.AddSingleton<ILoanEventPublisher, OutboxWriter>();
        services.AddSingleton<IOutboxStore, JdbcOutboxStore>();
        services.AddSingleton<IInbox, JdbcInbox>();
        services.AddSingleton<ILoanReplyPublisher, ReplyOutboxWriter>();
        services.AddSingleton<IIdempotencyStore>(provider => new JdbcIdempotencyStore(
            provider.GetRequiredService<JdbcClient>(),
            provider.GetRequiredService<TransactionTemplate>(),
            provider.GetRequiredService<TimeProvider>(),
            idempotencyTtl(provider)));
        return services;
    }
}
