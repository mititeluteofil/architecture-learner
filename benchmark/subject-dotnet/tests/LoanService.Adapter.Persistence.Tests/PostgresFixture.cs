using Testcontainers.PostgreSql;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>
/// One Postgres 16 container per test run, migrated with the real files from <c>infra/docker/db/migrations/loan</c>
/// (ADR-0018). Each test class builds a fixture and calls <see cref="Clean"/> before every test.
/// </summary>
internal sealed class PostgresFixture
{
    private static readonly Lazy<LoanDatabase> Shared = new(Start);

    private static LoanDatabase Start()
    {
        var container = new PostgreSqlBuilder("postgres:16").Build();
        container.StartAsync().GetAwaiter().GetResult();
        var connectionString = container.GetConnectionString();
        LoanMigrations.Apply(connectionString, Path.Combine(AppContext.BaseDirectory, "migrations", "loan"));
        return new LoanDatabase(connectionString);
    }

    public LoanDatabase Db { get; } = Shared.Value;

    public JdbcLoanRepository Loans { get; }

    public OutboxWriter OutboxWriter { get; }

    public JdbcOutbox Outbox { get; }

    public PostgresFixture()
    {
        Loans = new JdbcLoanRepository(Db);
        OutboxWriter = new OutboxWriter(Db);
        Outbox = new JdbcOutbox(Db);
    }

    public JdbcIdempotencyStore IdempotencyStore(TimeProvider clock) => new(Db, clock);

    public void Clean() => Db.Update("TRUNCATE outbox, idempotency_keys, installments, loans");

    public T InTx<T>(Func<T> action) => Db.InTransaction(action);

    public void InTx(Action action) => Db.InTransaction(action);

    public long Count(string table) => Db.Single($"SELECT count(*) FROM {table}", rs => rs.GetInt64(0));
}
