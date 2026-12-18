using LoanServicing.Payments.Application.Port.Out;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PostgreSQL adapter. The connection string carries <c>Search Path=payments</c> (the host reads
    /// <c>Payments:Database:Schema</c>). The host supplies <see cref="TimeProvider"/>, <see cref="IEnvelopeBuilder"/>
    /// and logging.
    /// </summary>
    public static IServiceCollection AddPaymentsPersistence(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        services.AddSingleton<PgClient>();
        services.AddSingleton<TransactionTemplate>();
        services.AddSingleton<IPaymentRepository, PostgresPaymentRepository>();
        services.AddSingleton<ISagaRepository, PostgresSagaRepository>();
        services.AddSingleton<IRefundRepository, PostgresRefundRepository>();
        services.AddSingleton<ILoanViewRepository, PostgresLoanViewRepository>();
        services.AddSingleton<PostgresInbox>();
        services.AddSingleton<PostgresOutbox>();
        services.AddSingleton<ISagaMessages, OutboxWriter>();
        return services;
    }
}
