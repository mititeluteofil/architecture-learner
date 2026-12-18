using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Model;
using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

public sealed class PostgresPaymentRepository(PgClient db) : IPaymentRepository
{
    private const string Columns =
        "id, loan_id, amount, currency, received_on, idempotency_key, request_hash, created_at";

    public void Insert(Payment payment)
    {
        try
        {
            db.Execute("""
                INSERT INTO payments (id, loan_id, amount, currency, received_on, idempotency_key, request_hash,
                                      created_at)
                VALUES (@id, @loan, @amount, @currency, @receivedOn, @key, @hash, @createdAt)
                """,
                ("id", payment.Id.Value),
                ("loan", payment.LoanId.Value),
                ("amount", payment.Amount.Amount),
                ("currency", payment.Amount.Currency.Code),
                ("receivedOn", payment.ReceivedOn),
                ("key", payment.IdempotencyKey),
                ("hash", payment.RequestHash),
                ("createdAt", payment.CreatedAt));
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            throw new DuplicateIdempotencyKey(payment.IdempotencyKey);
        }
    }

    public Payment? FindById(PaymentId id) =>
        db.QuerySingleOrDefault("SELECT " + Columns + " FROM payments WHERE id = @id", Map, ("id", id.Value));

    public Payment? FindByIdempotencyKey(string key) =>
        db.QuerySingleOrDefault("SELECT " + Columns + " FROM payments WHERE idempotency_key = @key", Map,
            ("key", key));

    private static Payment Map(NpgsqlDataReader reader) => new(
        new PaymentId(reader.GetGuid(0)),
        new LoanId(reader.GetGuid(1)),
        new Money(reader.GetDecimal(2), Currency.GetInstance(reader.GetString(3))),
        reader.GetFieldValue<DateOnly>(4),
        reader.GetString(5),
        reader.GetString(6),
        reader.GetFieldValue<DateTimeOffset>(7));
}
