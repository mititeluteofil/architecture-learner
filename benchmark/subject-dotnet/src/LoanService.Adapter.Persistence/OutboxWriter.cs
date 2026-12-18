using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Event;

namespace LoanServicing.LoanService.Adapter.Persistence;

/// <summary>
/// "Publishes" by inserting into <c>outbox</c> (ADR-0020), never into Kafka. It refuses to run outside the
/// loan's transaction, so an event can neither outlive a rolled-back change nor be written without one.
/// <para>
/// <c>occurred_at</c> is the database's <c>clock_timestamp()</c>, one insert per event: <c>now()</c> is the
/// transaction start and would tie for events written together (a payment that also pays the loan in full).
/// </para>
/// </summary>
public sealed class OutboxWriter(LoanDatabase db) : ILoanEventPublisher
{
    private const string Insert = """
        INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at, topic)
        VALUES (@id, @aggregateType, @aggregateId, @eventType, CAST(@payload AS jsonb), CAST(@headers AS jsonb),
                clock_timestamp(), @topic)
        """;

    public const string EventsTopic = "loan.events.v1";
    public const string RepliesTopic = "loan.replies.v1";

    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        db.RequireActive("Writing to the outbox");
        foreach (var e in events)
        {
            var mapped = OutboxEvents.Map(e);
            Write(e.LoanId.Value, mapped.Type, mapped.Data.ToJsonString(), EventsTopic);
        }
    }

    /// <summary>
    /// Writes a reply to <c>loan.replies.v1</c> (ADR-0024), in the caller's transaction like every outbox row.
    /// <paramref name="eventType"/> is e.g. <c>loan.PaymentAppliedToLoan.v1</c>; <paramref name="dataJson"/> is the envelope's data.
    /// </summary>
    public void AppendReply(Guid loanId, string eventType, string dataJson)
    {
        db.RequireActive("Writing a reply to the outbox");
        Write(loanId, eventType, dataJson, RepliesTopic);
    }

    private void Write(Guid loanId, string eventType, string dataJson, string topic) =>
        db.Update(
            Insert,
            ("id", Guid.NewGuid()),
            ("aggregateType", OutboxEvents.AggregateType),
            ("aggregateId", loanId),
            ("eventType", eventType),
            ("payload", dataJson),
            ("headers", "{}"),
            ("topic", topic));
}
