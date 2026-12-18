using System.Globalization;
using System.Text;
using System.Text.Json;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using Npgsql;
using NpgsqlTypes;
using static LoanServicing.PaymentsApplication.Port.Out.IPaymentMessagePublisher;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// Writes commands and events into the <c>outbox</c> table (ADR-0020), in the caller's transaction. The row holds the
/// message's <c>data</c> (the shapes in <c>contracts/events/payments</c>) and its type, such as
/// <c>payments.ApplyPaymentToLoan.v1</c>; the relay builds the envelope and picks the topic. The aggregate is the
/// loan, so the Kafka key is the loan id (ADR-0021).
/// </summary>
public sealed class OutboxWriter : IPaymentMessagePublisher
{
    internal const string AggregateType = "payment";

    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public OutboxWriter(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public void Publish(PaymentMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        DateTimeOffset now = _clock.GetUtcNow();
        var occurredAt = new DateTime(now.UtcTicks - (now.UtcTicks % 10), DateTimeKind.Utc); // whole microseconds
        string data = Data(message);
        _jdbc.Update(
            """
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
            VALUES (@id, @type, @aggregate, @eventType, @payload, '{}'::jsonb, @occurredAt)
            """,
            p =>
            {
                p.Set("id", Guid.NewGuid())
                    .Set("type", AggregateType)
                    .Set("aggregate", message.LoanId.Value)
                    .Set("eventType", EventType(message));
                p.Add(new NpgsqlParameter("payload", NpgsqlDbType.Jsonb) { Value = data });
                p.Set("occurredAt", occurredAt);
            });
    }

    internal static string EventType(PaymentMessage message) => "payments." + message.GetType().Name + ".v1";

    /// <summary>The message's <c>data</c>. A message type that is not mapped here is refused.</summary>
    internal static string Data(PaymentMessage message)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, JsonText.Writer))
        {
            json.WriteStartObject();
            switch (message)
            {
                case ApplyPaymentToLoan m:
                    json.WriteString("sagaId", m.SagaId.ToString());
                    json.WriteString("commandId", m.CommandId.ToString());
                    json.WriteString("paymentId", m.PaymentId.ToString());
                    json.WriteString("loanId", m.LoanId.ToString());
                    Money(json, "amount", m.Amount);
                    json.WriteString("receivedOn", Iso(m.ReceivedOn));
                    break;
                case RefundRequested m:
                    json.WriteString("refundId", m.RefundId.ToString());
                    json.WriteString("sagaId", m.SagaId.ToString());
                    json.WriteString("paymentId", m.PaymentId.ToString());
                    json.WriteString("loanId", m.LoanId.ToString());
                    Money(json, "amount", m.Amount);
                    json.WriteString("reason", m.Reason.ToString());
                    break;
                case PaymentCompleted m:
                    json.WriteString("paymentId", m.PaymentId.ToString());
                    json.WriteString("sagaId", m.SagaId.ToString());
                    json.WriteString("loanId", m.LoanId.ToString());
                    Money(json, "amount", m.Amount);
                    Money(json, "applied", m.Applied);
                    Money(json, "refunded", m.Refunded);
                    break;
                case PaymentRefunded m:
                    json.WriteString("paymentId", m.PaymentId.ToString());
                    json.WriteString("sagaId", m.SagaId.ToString());
                    json.WriteString("loanId", m.LoanId.ToString());
                    Money(json, "amount", m.Amount);
                    json.WriteString("reason", (m.Reason ?? throw new InvalidOperationException("PaymentRefunded needs a reason")).ToString());
                    break;
                default:
                    throw new InvalidOperationException("Unmapped payment message " + message.GetType().Name);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Money(Utf8JsonWriter json, string name, Money money)
    {
        json.WriteStartObject(name);
        json.WriteString("amount", money.Amount.ToString(CultureInfo.InvariantCulture));
        json.WriteString("currency", money.Currency.CurrencyCode);
        json.WriteEndObject();
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
