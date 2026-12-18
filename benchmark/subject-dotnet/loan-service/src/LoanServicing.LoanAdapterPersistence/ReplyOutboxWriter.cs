using System.Globalization;
using System.Text;
using System.Text.Json;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using Npgsql;
using NpgsqlTypes;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>
/// Writes replies into the same <c>outbox</c> table as the events (ADR-0020), in the caller's transaction. The relay
/// routes them by type to <c>loan.replies.v1</c>. The row holds the reply's <c>data</c> (the shape in
/// <c>contracts/events/loan</c>); the aggregate is the loan, so the key is the loan id.
/// </summary>
public sealed class ReplyOutboxWriter : ILoanReplyPublisher
{
    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public ReplyOutboxWriter(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public void Publish(ILoanReplyPublisher.LoanReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        DateTimeOffset now = _clock.GetUtcNow();
        var occurredAt = new DateTime(now.UtcTicks - (now.UtcTicks % 10), DateTimeKind.Utc);
        _jdbc.Update(
            """
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
            VALUES (@id, @type, @aggregate, @eventType, @payload, '{}'::jsonb, @occurredAt)
            """,
            p =>
            {
                p.Set("id", Guid.NewGuid())
                    .Set("type", OutboxWriter.AggregateType)
                    .Set("aggregate", reply.LoanId.Value)
                    .Set("eventType", EventType(reply));
                p.Add(new NpgsqlParameter("payload", NpgsqlDbType.Jsonb) { Value = Data(reply) });
                p.Set("occurredAt", occurredAt);
            });
    }

    internal static string EventType(ILoanReplyPublisher.LoanReply reply) => "loan." + reply.GetType().Name + ".v1";

    /// <summary>Exhaustive over the replies: a new one is a <see cref="InvalidOperationException"/> until it is mapped.</summary>
    internal static string Data(ILoanReplyPublisher.LoanReply reply)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, JsonText.Writer))
        {
            json.WriteStartObject();
            json.WriteString("sagaId", reply.SagaId.ToString());
            json.WriteString("commandId", reply.CommandId.ToString());
            json.WriteString("paymentId", reply.PaymentId.Value.ToString());
            json.WriteString("loanId", reply.LoanId.ToString());
            switch (reply)
            {
                case ILoanReplyPublisher.PaymentAppliedToLoan r:
                    Money(json, "applied", r.Applied);
                    Money(json, "excess", r.Excess);
                    break;
                case ILoanReplyPublisher.PaymentRejectedByLoan r:
                    json.WriteString("reason", ReasonName(r.Reason));
                    break;
                default:
                    throw new InvalidOperationException("Unknown reply " + reply.GetType().Name);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string ReasonName(ILoanReplyPublisher.Reason reason) => reason switch
    {
        ILoanReplyPublisher.Reason.LoanClosed => "LOAN_CLOSED",
        ILoanReplyPublisher.Reason.CurrencyMismatch => "CURRENCY_MISMATCH",
        ILoanReplyPublisher.Reason.NotFound => "NOT_FOUND",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static void Money(Utf8JsonWriter json, string name, Money money)
    {
        json.WriteStartObject(name);
        json.WriteString("amount", money.Amount.ToString(CultureInfo.InvariantCulture));
        json.WriteString("currency", money.Currency.CurrencyCode);
        json.WriteEndObject();
    }
}
