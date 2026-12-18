using LoanServicing.Payments.Adapter.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LoanServicing.Payments.Adapter.Persistence.Tests;

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}

/// <summary>
/// One Postgres 16 container per run; the real migrations run once into the <c>payments</c> schema, like in the app,
/// and tables are emptied per test.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public PgClient Db { get; private set; } = null!;

    public TransactionTemplate Tx { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var connectionString = _postgres.GetConnectionString() + ";Search Path=payments";
        DatabaseMigrator.Migrate(connectionString, RepoRoot.Path("infra", "docker", "db", "migrations", "payments"),
            "payments");
        DataSource = NpgsqlDataSource.Create(connectionString);
        Db = new PgClient(DataSource);
        Tx = new TransactionTemplate(DataSource);
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public PostgresOutbox Outbox() => new(Db, Tx, NullLogger<PostgresOutbox>.Instance);

    public void EmptyTables() =>
        Db.Execute("TRUNCATE refunds, payment_sagas, payments, outbox, inbox, loan_view CASCADE");

    public long Count(string table) => Db.Query("SELECT count(*) FROM " + table, r => r.GetInt64(0)).Single();
}

/// <summary>Finds the repository root by walking up to the solution file.</summary>
internal static class RepoRoot
{
    public static string Path(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return System.IO.Path.Combine([dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"), .. parts]);
    }
}
