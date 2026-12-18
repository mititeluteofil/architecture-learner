using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Writes events into <c>outbox</c> inside the caller's transaction instead of sending them (ADR-0020).
/// Events from one command share a clock reading, so they are spaced 1 µs apart to keep their order
/// (the relay sorts by <c>occurred_at</c>).
/// </summary>
public sealed class OutboxWriter(PgClient db, TimeProvider clock, IOutboxEventSerializer serializer)
    : ILoanEventPublisher
{
    internal const string AggregateType = "Loan";

    public void Publish(IReadOnlyList<LoanEvent> events)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var baseTime = new DateTimeOffset(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
        for (var i = 0; i < events.Count; i++)
        {
            var loanEvent = events[i];
            var serialized = serializer.Serialize(loanEvent);
            db.Execute("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
                VALUES (@id, @type, @aggregate, @eventType, CAST(@payload AS jsonb), CAST(@headers AS jsonb),
                        @occurredAt)
                """,
                ("id", Guid.NewGuid()),
                ("type", AggregateType),
                ("aggregate", loanEvent.LoanId.Value),
                ("eventType", serialized.EventType),
                ("payload", serialized.PayloadJson),
                ("headers", serialized.HeadersJson),
                ("occurredAt", baseTime.AddTicks(i * TimeSpan.TicksPerMicrosecond)));
        }
    }
}
