using Testcontainers.PostgreSql;

namespace LoanServicing.PaymentsService.Adapter.Persistence.Tests;

/// <summary>
/// One Postgres 16 container per test run, migrated with the real files from <c>infra/docker/db/migrations/payments</c>
/// into the <c>payments</c> schema (ADR-0018, ADR-0022). Each test class builds a fixture and calls <see cref="Clean"/>.
/// </summary>
internal sealed class PostgresFixture
{
    private static readonly Lazy<PaymentsDatabase> Shared = new(Start);

    private static PaymentsDatabase Start()
    {
        var container = new PostgreSqlBuilder("postgres:16").Build();
        container.StartAsync().GetAwaiter().GetResult();
        var connectionString = container.GetConnectionString() + ";Search Path=payments";
        PaymentsMigrations.Apply(connectionString, Path.Combine(AppContext.BaseDirectory, "migrations", "payments"));
        return new PaymentsDatabase(connectionString);
    }

    public TimeProvider Clock { get; } = TimeProvider.System;

    public PaymentsDatabase Db { get; } = Shared.Value;

    public JdbcPaymentRepository Payments { get; }

    public JdbcSagaRepository Sagas { get; }

    public JdbcRefundRequests Refunds { get; }

    public JdbcInbox Inbox { get; }

    public JdbcLoanViews LoanViews { get; }

    public PaymentOutboxWriter Messages { get; }

    public JdbcOutbox Outbox { get; }

    public PostgresFixture()
    {
        Payments = new JdbcPaymentRepository(Db, Clock);
        Sagas = new JdbcSagaRepository(Db, Clock);
        Refunds = new JdbcRefundRequests(Db, Clock);
        Inbox = new JdbcInbox(Db, Clock);
        LoanViews = new JdbcLoanViews(Db, Clock);
        Messages = new PaymentOutboxWriter(Db);
        Outbox = new JdbcOutbox(Db);
    }

    public JdbcIdempotencyStore IdempotencyStore(TimeProvider clock) => new(Db, clock);

    public void Clean() =>
        Db.Update("TRUNCATE outbox, inbox, idempotency_keys, loan_view, refunds, payment_sagas, payments");

    public T InTx<T>(Func<T> action) => Db.InTransaction(action);

    public void InTx(Action action) => Db.InTransaction(action);

    public long Count(string table) => Db.Single($"SELECT count(*) FROM {table}", rs => rs.GetInt64(0));
}
