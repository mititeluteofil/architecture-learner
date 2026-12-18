using DbUp;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LoanServicing.PaymentsAdapterPersistence.Tests;

/// <summary>One Postgres 16 container for the whole test run, migrated with the real SQL files (ADR-0018).</summary>
internal static class PostgresSupport
{
    internal static readonly string Migrations = Path.Combine(AppContext.BaseDirectory, "migrations", "payments");

    internal static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "contracts", "events", "payments");

    private static readonly Lazy<NpgsqlDataSource> Source = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static NpgsqlDataSource DataSource => Source.Value;

    internal static JdbcClient Jdbc() => new(DataSource);

    internal static TransactionTemplate Transaction() => new(DataSource);

    private static NpgsqlDataSource Start()
    {
        var postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        postgres.StartAsync().GetAwaiter().GetResult();
        string connectionString = postgres.GetConnectionString();
        var result = DeployChanges.To.PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(Migrations)
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build()
            .PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException("Migration failed", result.Error);
        }

        return NpgsqlDataSource.Create(connectionString);
    }
}
