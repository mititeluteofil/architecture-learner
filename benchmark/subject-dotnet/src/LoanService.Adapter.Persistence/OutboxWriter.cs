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
        INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
        VALUES (@id, @aggregateType, @aggregateId, @eventType, CAST(@payload AS jsonb), CAST(@headers AS jsonb),
                clock_timestamp())
        """;

    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        db.RequireActive("Writing to the outbox");
        foreach (var e in events)
        {
            var mapped = OutboxEvents.Map(e);
            db.Update(
                Insert,
                ("id", Guid.NewGuid()),
                ("aggregateType", OutboxEvents.AggregateType),
                ("aggregateId", e.LoanId.Value),
                ("eventType", mapped.Type),
                ("payload", mapped.Data.ToJsonString()),
                ("headers", "{}"));
        }
    }
}
