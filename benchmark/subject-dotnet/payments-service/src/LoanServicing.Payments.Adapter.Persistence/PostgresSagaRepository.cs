using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;
using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary><c>payment_sagas</c>, with an optimistic version check on every update (the saga's <c>Version</c>).</summary>
public sealed class PostgresSagaRepository(PgClient db, TimeProvider clock) : ISagaRepository
{
    private const string Select = """
        SELECT s.id, s.payment_id, s.command_id, s.state, s.step, s.attempts, s.deadline, s.version,
               s.applied_amount, s.excess_amount, s.rejection_reason, s.failure_reason,
               p.loan_id, p.amount, p.currency
          FROM payment_sagas s JOIN payments p ON p.id = s.payment_id
        """;

    public void Insert(PaymentAllocationSaga saga) => db.Execute("""
        INSERT INTO payment_sagas (id, payment_id, command_id, state, step, attempts, deadline, version,
                                   applied_amount, excess_amount, rejection_reason, failure_reason,
                                   created_at, updated_at)
        VALUES (@id, @payment, @command, @state, @step, @attempts, @deadline, @version,
                @applied, @excess, @rejection, @failure, @now, @now)
        """,
        ("id", saga.Id.Value),
        ("payment", saga.PaymentId.Value),
        ("command", saga.CommandId.Value),
        ("state", saga.State.Code),
        ("step", saga.State.Step),
        ("attempts", saga.Attempts),
        ("deadline", saga.Deadline),
        ("version", saga.Version),
        ("applied", saga.Applied?.Amount),
        ("excess", saga.Excess?.Amount),
        ("rejection", saga.Rejection?.ToString()),
        ("failure", saga.Failure),
        ("now", clock.GetUtcNow()));

    public void Update(PaymentAllocationSaga saga)
    {
        var updated = db.Execute("""
            UPDATE payment_sagas
               SET state = @state, step = @step, attempts = @attempts, deadline = @deadline,
                   applied_amount = @applied, excess_amount = @excess, rejection_reason = @rejection,
                   failure_reason = @failure, version = version + 1, updated_at = @now
             WHERE id = @id AND version = @version
            """,
            ("id", saga.Id.Value),
            ("state", saga.State.Code),
            ("step", saga.State.Step),
            ("attempts", saga.Attempts),
            ("deadline", saga.Deadline),
            ("applied", saga.Applied?.Amount),
            ("excess", saga.Excess?.Amount),
            ("rejection", saga.Rejection?.ToString()),
            ("failure", saga.Failure),
            ("version", saga.Version),
            ("now", clock.GetUtcNow()));
        if (updated == 0)
        {
            throw new SagaConcurrentModification(saga.Id.ToString(), saga.Version);
        }
    }

    public PaymentAllocationSaga? FindById(SagaId id) =>
        db.QuerySingleOrDefault(Select + " WHERE s.id = @id", Map, ("id", id.Value));

    public PaymentAllocationSaga? FindByPaymentId(PaymentId paymentId) =>
        db.QuerySingleOrDefault(Select + " WHERE s.payment_id = @payment", Map, ("payment", paymentId.Value));

    public IReadOnlyList<SagaId> FindDue(DateTimeOffset now, int limit) => db.Query("""
        SELECT id FROM payment_sagas
         WHERE state = 'AWAITING_LOAN' AND deadline <= @now
         ORDER BY deadline
         LIMIT @limit
        """,
        reader => new SagaId(reader.GetGuid(0)),
        ("now", now), ("limit", limit));

    private static PaymentAllocationSaga Map(NpgsqlDataReader reader)
    {
        var currency = Currency.GetInstance(reader.GetString(14));
        return new PaymentAllocationSaga(
            new SagaId(reader.GetGuid(0)),
            new PaymentId(reader.GetGuid(1)),
            new LoanId(reader.GetGuid(12)),
            new Money(reader.GetDecimal(13), currency),
            new CommandId(reader.GetGuid(2)),
            SagaState.Of(reader.GetString(3), reader.GetString(4)),
            reader.GetInt32(5),
            reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6),
            reader.GetInt64(7),
            MoneyOrNull(reader, 8, currency),
            MoneyOrNull(reader, 9, currency),
            reader.IsDBNull(10) ? null : Enum.Parse<RejectionReason>(reader.GetString(10)),
            reader.IsDBNull(11) ? null : reader.GetString(11));
    }

    private static Money? MoneyOrNull(NpgsqlDataReader reader, int ordinal, Currency currency) =>
        reader.IsDBNull(ordinal) ? null : new Money(reader.GetDecimal(ordinal), currency);
}
