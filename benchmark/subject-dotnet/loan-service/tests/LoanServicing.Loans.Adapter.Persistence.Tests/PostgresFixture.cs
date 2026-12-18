using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}

/// <summary>One Postgres 16 container per run; the real migrations run once, tables are emptied per test.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public PgClient Db { get; private set; } = null!;

    public TransactionTemplate Tx { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var connectionString = _postgres.GetConnectionString();
        DatabaseMigrator.Migrate(connectionString, RepoRoot.Path("infra", "docker", "db", "migrations", "loan"));
        DataSource = NpgsqlDataSource.Create(connectionString);
        Db = new PgClient(DataSource);
        Tx = new TransactionTemplate(DataSource);
    }

    public async Task DisposeAsync()
    {
        await DataSource.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public PostgresOutboxStore OutboxStore() => new(Db, Tx, NullLogger<PostgresOutboxStore>.Instance);

    public void EmptyTables() => Db.Execute("TRUNCATE outbox, installments, loans, idempotency_keys");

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
