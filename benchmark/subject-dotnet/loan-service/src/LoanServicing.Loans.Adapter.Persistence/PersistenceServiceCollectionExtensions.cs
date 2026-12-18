using LoanServicing.Loans.Application.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LoanServicing.Loans.Adapter.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PostgreSQL adapter. The host supplies <see cref="TimeProvider"/>, <see cref="IOutboxEventSerializer"/>
    /// and logging.
    /// </summary>
    public static IServiceCollection AddLoanPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<PgClient>();
        services.AddSingleton<TransactionTemplate>();
        services.AddSingleton<ILoanRepository, PostgresLoanRepository>();
        services.AddSingleton<ILoanEventPublisher, OutboxWriter>();
        services.AddSingleton<PostgresOutboxStore>();
        services.AddSingleton<PostgresIdempotencyStore>();
        services.AddSingleton<PostgresInbox>();
        return services;
    }
}
