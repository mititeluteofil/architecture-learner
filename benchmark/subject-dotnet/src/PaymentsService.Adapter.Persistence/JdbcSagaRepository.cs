using LoanServicing.PaymentsService.Application.Error;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using Npgsql;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// <c>payment_sagas</c> table (ADR-0023). The state is stored as its name plus the columns that state needs; the
/// <c>version</c> column is the optimistic lock. A saga is only ever written inside the use case's transaction.
/// </summary>
public sealed class JdbcSagaRepository(PaymentsDatabase db, TimeProvider clock) : ISagaRepository
{
    private const string Select = """
        SELECT s.id, s.payment_id, s.state, s.attempts, s.deadline, s.version, s.command_id, s.applied,
               s.excess, s.refunded, s.reason, p.loan_id, p.amount, p.currency
          FROM payment_sagas s JOIN payments p ON p.id = s.payment_id
        """;

    public void Save(PaymentAllocationSaga saga)
    {
        ArgumentNullException.ThrowIfNull(saga);
        db.RequireActive("Saving a saga");
        var columns = Columns.Of(saga.State);
        var parameters = columns.Parameters(saga, clock.GetUtcNow());
        int rows;
        if (saga.Version == 0)
        {
            rows = db.Update(
                """
                INSERT INTO payment_sagas (id, payment_id, state, step, attempts, deadline, version,
                       command_id, applied, excess, refunded, reason, created_at, updated_at)
                VALUES (@id, @paymentId, @state, @step, @attempts, @deadline, 1,
                        @commandId, @applied, @excess, @refunded, @reason, @now, @now)
                """,
                parameters);
        }
        else
        {
            rows = db.Update(
                """
                UPDATE payment_sagas
                   SET state = @state, step = @step, attempts = @attempts, deadline = @deadline,
                       command_id = @commandId, applied = @applied, excess = @excess,
                       refunded = @refunded, reason = @reason, updated_at = @now,
                       version = version + 1
                 WHERE id = @id AND version = @version
                """,
                [.. parameters, ("version", saga.Version)]);
        }

        if (rows != 1)
        {
            throw new ConcurrentModification(saga.Id);
        }
    }

    public PaymentAllocationSaga? FindById(Guid id) =>
        db.Query(Select + " WHERE s.id = @id", Map, ("id", id)).SingleOrDefault();

    public PaymentAllocationSaga? FindByPaymentId(Guid paymentId) =>
        db.Query(Select + " WHERE s.payment_id = @id", Map, ("id", paymentId)).SingleOrDefault();

    public IReadOnlyList<PaymentAllocationSaga> LockTimedOut(DateTimeOffset now, int limit)
    {
        db.RequireActive("Locking timed-out sagas");
        return db.Query(
            Select + """

             WHERE s.state = 'AWAITING_LOAN' AND s.deadline <= @now
             ORDER BY s.deadline
             LIMIT @limit
               FOR UPDATE OF s SKIP LOCKED
            """,
            Map,
            ("now", now.ToUniversalTime()),
            ("limit", limit));
    }

    private static PaymentAllocationSaga Map(NpgsqlDataReader rs)
    {
        var id = rs.GetGuid(0);
        var currency = Currency.Of(rs.GetString(13).Trim());
        var amount = new Money(rs.GetDecimal(12), currency);
        var stateName = rs.GetString(2);
        SagaState state = stateName switch
        {
            "RECEIVED" => new SagaState.Received(),
            "AWAITING_LOAN" => new SagaState.AwaitingLoan(rs.GetGuid(6), rs.GetInt32(3), rs.GetFieldValue<DateTimeOffset>(4)),
            "APPLIED" => new SagaState.Applied(MoneyAt(rs, 7, currency), MoneyAt(rs, 8, currency)),
            "REFUND_PENDING" => new SagaState.RefundPending(
                PaymentAllocationSaga.RefundIdOf(id),
                MoneyAt(rs, 9, currency),
                MoneyAt(rs, 7, currency),
                rs.IsDBNull(10) ? null : Enum.Parse<RejectionReason>(rs.GetString(10))),
            "COMPLETED" => new SagaState.Completed(MoneyAt(rs, 7, currency), MoneyAt(rs, 9, currency)),
            "REFUNDED" => new SagaState.Refunded(MoneyAt(rs, 9, currency), Enum.Parse<RejectionReason>(rs.GetString(10))),
            "FAILED" => new SagaState.Failed(rs.GetString(10)),
            _ => throw new InvalidOperationException($"Unknown saga state {stateName}"),
        };
        return PaymentAllocationSaga.Reconstitute(id, rs.GetGuid(1), rs.GetGuid(11), amount, state, rs.GetInt64(5));
    }

    private static Money MoneyAt(NpgsqlDataReader rs, int column, Currency currency) =>
        new(rs.IsDBNull(column) ? 0m : rs.GetDecimal(column), currency);

    /// <summary>The columns one state uses; the rest stay null.</summary>
    private sealed record Columns(
        string State, string Step, int Attempts, DateTimeOffset? Deadline, Guid? CommandId, decimal? Applied,
        decimal? Excess, decimal? Refunded, string? Reason)
    {
        public static Columns Of(SagaState state) => state switch
        {
            SagaState.Received s => new Columns(s.StateName, s.Step, 0, null, null, null, null, null, null),
            SagaState.AwaitingLoan s =>
                new Columns(s.StateName, s.Step, s.Attempts, s.Deadline, s.CommandId, null, null, null, null),
            SagaState.Applied s =>
                new Columns(s.StateName, s.Step, 0, null, null, s.AppliedAmount.Amount, s.Excess.Amount, null, null),
            SagaState.RefundPending s => new Columns(
                s.StateName, s.Step, 0, null, null, s.AppliedAmount.Amount, null, s.RefundAmount.Amount, s.Reason?.ToString()),
            SagaState.Completed s => new Columns(
                s.StateName, s.Step, 0, null, null, s.AppliedAmount.Amount, null, s.RefundedAmount.Amount, null),
            SagaState.Refunded s => new Columns(
                s.StateName, s.Step, 0, null, null, null, null, s.RefundedAmount.Amount, s.Reason.ToString()),
            SagaState.Failed s => new Columns(s.StateName, s.Step, 0, null, null, null, null, null, s.Cause),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown saga state"),
        };

        public (string Name, object? Value)[] Parameters(PaymentAllocationSaga saga, DateTimeOffset now) =>
        [
            ("id", saga.Id),
            ("paymentId", saga.PaymentId),
            ("state", State),
            ("step", Step),
            ("attempts", Attempts),
            ("deadline", Deadline?.ToUniversalTime()),
            ("commandId", CommandId),
            ("applied", Applied),
            ("excess", Excess),
            ("refunded", Refunded),
            ("reason", Reason),
            ("now", now),
        ];
    }
}
