using System.Globalization;
using System.Text;
using System.Text.Json;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Model;
using Npgsql;
using NpgsqlTypes;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>
/// Writes events into the <c>outbox</c> table (ADR-0020), in the caller's transaction; nothing reaches Kafka here.
/// The row holds the event's <c>data</c> (the shape in <c>contracts/events/loan</c>) and its type, such as
/// <c>loan.PaymentApplied.v1</c>; the envelope is built when the relay sends it.
/// </summary>
public sealed class OutboxWriter : ILoanEventPublisher
{
    internal const string AggregateType = "loan";

    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public OutboxWriter(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    /// <summary>Events of one save get timestamps 1 microsecond apart, so their order survives <c>ORDER BY occurred_at</c>.</summary>
    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        DateTimeOffset now = _clock.GetUtcNow();
        long baseTicks = now.UtcTicks - (now.UtcTicks % 10); // 10 ticks of 100 ns are 1 microsecond
        for (int i = 0; i < events.Count; i++)
        {
            LoanEvent loanEvent = events[i];
            var occurredAt = new DateTime(baseTicks + (i * 10L), DateTimeKind.Utc);
            _jdbc.Update(
                """
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                VALUES (@id, @type, @aggregate, @eventType, @payload, '{}'::jsonb, @occurredAt)
                """,
                p =>
                {
                    p.Set("id", Guid.NewGuid())
                        .Set("type", AggregateType)
                        .Set("aggregate", loanEvent.LoanId.Value)
                        .Set("eventType", EventType(loanEvent));
                    p.Add(new NpgsqlParameter("payload", NpgsqlDbType.Jsonb) { Value = Data(loanEvent) });
                    p.Set("occurredAt", occurredAt);
                });
        }
    }

    internal static string EventType(LoanEvent loanEvent) => "loan." + loanEvent.GetType().Name + ".v1";

    /// <summary>Exhaustive over the sealed events: <c>Match</c> names each, so a new event type does not compile until it is mapped.</summary>
    internal static string Data(LoanEvent loanEvent)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, JsonText.Writer))
        {
            json.WriteStartObject();
            json.WriteString("loanId", loanEvent.LoanId.ToString());
            loanEvent.Match<object?>(
                loanOriginated: e =>
                {
                    json.WriteString("borrowerId", e.Borrower.Value.ToString());
                    Money(json, "principal", e.Principal);
                    json.WriteString("annualInterestRatePercent", Plain(e.Rate.AnnualPercent));
                    json.WriteNumber("termMonths", e.Term.Months);
                    json.WriteString("firstDueDate", Iso(e.FirstDue));
                    return null;
                },
                loanActivated: e => On(json, e.On),
                paymentApplied: e =>
                {
                    json.WriteString("paymentId", e.PaymentId.Value.ToString());
                    Money(json, "applied", e.Applied);
                    Money(json, "excess", e.Excess);
                    json.WriteString("on", Iso(e.On));
                    return null;
                },
                loanDelinquent: e =>
                {
                    json.WriteString("on", Iso(e.On));
                    json.WriteNumber("daysPastDue", e.DaysPastDue);
                    return null;
                },
                loanCured: e => On(json, e.On),
                loanPaidInFull: e => On(json, e.On),
                loanClosed: e => On(json, e.On));
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static object? On(Utf8JsonWriter json, DateOnly on)
    {
        json.WriteString("on", Iso(on));
        return null;
    }

    private static void Money(Utf8JsonWriter json, string name, Money money)
    {
        json.WriteStartObject(name);
        json.WriteString("amount", Plain(money.Amount));
        json.WriteString("currency", money.Currency.CurrencyCode);
        json.WriteEndObject();
    }

    private static string Plain(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
