using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Model;
using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

public sealed class PostgresRefundRepository(PgClient db) : IRefundRepository
{
    private const string Columns =
        "id, payment_id, saga_id, amount, currency, cause, status, attempts, last_error, created_at, issued_at";

    public void InsertIfAbsent(Refund refund) => db.Execute("""
        INSERT INTO refunds (id, payment_id, saga_id, amount, currency, cause, status, attempts, created_at)
        VALUES (@id, @payment, @saga, @amount, @currency, @cause, @status, 0, @createdAt)
        ON CONFLICT (id) DO NOTHING
        """,
        ("id", refund.Id.Value),
        ("payment", refund.PaymentId.Value),
        ("saga", refund.SagaId.Value),
        ("amount", refund.Amount.Amount),
        ("currency", refund.Amount.Currency.Code),
        ("cause", refund.Cause.ToString()),
        ("status", refund.Status.ToString()),
        ("createdAt", refund.CreatedAt));

    public IReadOnlyList<Refund> FindPending(int limit) => db.Query(
        "SELECT " + Columns + " FROM refunds WHERE status = 'PENDING' ORDER BY created_at LIMIT @limit", Map,
        ("limit", limit));

    public IReadOnlyList<Refund> FindForPayment(PaymentId paymentId) => db.Query(
        "SELECT " + Columns + " FROM refunds WHERE payment_id = @payment ORDER BY created_at", Map,
        ("payment", paymentId.Value));

    public bool MarkIssued(RefundId id, DateTimeOffset at) => db.Execute("""
        UPDATE refunds SET status = 'ISSUED', issued_at = @at, attempts = attempts + 1, last_error = NULL
         WHERE id = @id AND status = 'PENDING'
        """,
        ("id", id.Value), ("at", at)) == 1;

    public void RecordFailure(RefundId id, string error) => db.Execute(
        "UPDATE refunds SET attempts = attempts + 1, last_error = @error WHERE id = @id",
        ("id", id.Value), ("error", error));

    private static Refund Map(NpgsqlDataReader reader) => new(
        new RefundId(reader.GetGuid(0)),
        new PaymentId(reader.GetGuid(1)),
        new SagaId(reader.GetGuid(2)),
        new Money(reader.GetDecimal(3), Currency.GetInstance(reader.GetString(4))),
        Enum.Parse<RefundCause>(reader.GetString(5)),
        Enum.Parse<RefundStatus>(reader.GetString(6)),
        reader.GetInt32(7),
        reader.IsDBNull(8) ? null : reader.GetString(8),
        reader.GetFieldValue<DateTimeOffset>(9),
        reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10));
}
