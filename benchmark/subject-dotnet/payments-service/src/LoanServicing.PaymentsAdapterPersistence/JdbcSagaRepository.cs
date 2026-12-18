using LoanServicing.PaymentsApplication.Error;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Npgsql;
using Saga = LoanServicing.PaymentsDomain.Model.Saga;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary><c>payment_sagas</c>: exactly the columns of ADR-0023, with <c>version</c> as the optimistic lock (ADR-0019).</summary>
public sealed class JdbcSagaRepository : ISagaRepository
{
    private const string Columns = "id, payment_id, state, step, attempts, deadline, version";

    private readonly JdbcClient _jdbc;

    public JdbcSagaRepository(JdbcClient jdbc)
    {
        _jdbc = jdbc;
    }

    public void Insert(Saga saga)
    {
        ArgumentNullException.ThrowIfNull(saga);
        SagaState state = Stored(saga);
        _jdbc.Update(
            """
            INSERT INTO payment_sagas (id, payment_id, state, step, attempts, deadline, version)
            VALUES (@id, @payment, @state, @step, @attempts, @deadline, @version)
            """,
            p => p.Set("id", saga.Id.Value)
                .Set("payment", saga.PaymentId.Value)
                .Set("state", PaymentAllocationSaga.NameOf(state))
                .Set("step", PaymentAllocationSaga.StepOf(state).ToString())
                .Set("attempts", PaymentAllocationSaga.AttemptsOf(state))
                .Set("deadline", Rows.Timestamp(saga.Deadline))
                .Set("version", saga.Version));
    }

    public Saga? FindByPaymentId(PaymentId paymentId)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        return First(_jdbc.Query(
            "SELECT " + Columns + " FROM payment_sagas WHERE payment_id = @payment",
            p => p.Set("payment", paymentId.Value),
            Map));
    }

    public Saga? LockById(SagaId id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return First(_jdbc.Query(
            "SELECT " + Columns + " FROM payment_sagas WHERE id = @id FOR UPDATE",
            p => p.Set("id", id.Value),
            Map));
    }

    public void Update(Saga saga)
    {
        ArgumentNullException.ThrowIfNull(saga);
        SagaState state = Stored(saga);
        int updated = _jdbc.Update(
            """
            UPDATE payment_sagas SET state = @state, step = @step, attempts = @attempts, deadline = @deadline,
                version = version + 1
            WHERE id = @id AND version = @version
            """,
            p => p.Set("id", saga.Id.Value)
                .Set("state", PaymentAllocationSaga.NameOf(state))
                .Set("step", PaymentAllocationSaga.StepOf(state).ToString())
                .Set("attempts", PaymentAllocationSaga.AttemptsOf(state))
                .Set("deadline", Rows.Timestamp(saga.Deadline))
                .Set("version", saga.Version));
        if (updated == 0)
        {
            throw new ConcurrentModification(saga.Id);
        }
    }

    public IReadOnlyList<SagaId> FindDueAwaitingLoan(DateTimeOffset now, int limit) => Due("AWAITING_LOAN", now, limit);

    public IReadOnlyList<SagaId> FindDueRefunds(DateTimeOffset now, int limit) => Due("REFUND_PENDING", now, limit);

    private List<SagaId> Due(string state, DateTimeOffset now, int limit) =>
        _jdbc.Query(
            """
            SELECT id FROM payment_sagas WHERE state = @state AND deadline <= @now
            ORDER BY deadline LIMIT @limit
            """,
            p => p.Set("state", state).Set("now", now.UtcDateTime).Set("limit", limit),
            rs => new SagaId(Rows.Get<Guid>(rs, "id")));

    private static Saga? First(List<Saga> found) => found.Count == 0 ? null : found[0];

    /// <summary><c>Applied</c> is settled in the transition that reaches it, so it is never stored.</summary>
    private static SagaState Stored(Saga saga) =>
        saga.State is SagaState.Applied
            ? throw new InvalidOperationException("Saga " + saga.Id + " is in the transient Applied state")
            : saga.State;

    private static Saga Map(NpgsqlDataReader rs)
    {
        SagaState state = PaymentAllocationSaga.Restore(Rows.Text(rs, "state"), Rows.Text(rs, "step"), Rows.Get<int>(rs, "attempts"));
        return new Saga(
            new SagaId(Rows.Get<Guid>(rs, "id")),
            new PaymentId(Rows.Get<Guid>(rs, "payment_id")),
            state,
            Rows.Instant(rs, "deadline"),
            Rows.Get<long>(rs, "version"));
    }
}
