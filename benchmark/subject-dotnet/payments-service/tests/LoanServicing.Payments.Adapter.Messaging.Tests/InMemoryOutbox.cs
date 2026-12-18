using LoanServicing.Payments.Adapter.Messaging;

namespace LoanServicing.Payments.Adapter.Messaging.Tests;

/// <summary>Behaves like the Postgres outbox (same <see cref="IOutboxSource"/> contract) so the relay can be tested alone.</summary>
internal sealed class InMemoryOutbox : IOutboxSource
{
    public sealed class Row(OutboxMessage message)
    {
        public OutboxMessage Message { get; } = message;

        public DateTimeOffset? PublishedAt { get; set; }

        public int Attempts { get; set; }
    }

    private readonly Lock _lock = new();

    public List<Row> Rows { get; } = [];

    public Row Add(PaymentsEnvelopes.Outgoing outgoing, DateTimeOffset occurredAt)
    {
        var row = new Row(new OutboxMessage(Guid.NewGuid(), outgoing.Topic, outgoing.Key, outgoing.Type,
            outgoing.EnvelopeJson, outgoing.HeadersJson, occurredAt, 0));
        Rows.Add(row);
        return row;
    }

    public int RelayBatch(int limit, Action<OutboxMessage> handler)
    {
        lock (_lock)
        {
            var batch = Rows.Where(r => r.PublishedAt is null).OrderBy(r => r.Message.OccurredAt).Take(limit).ToList();
            var published = 0;
            foreach (var row in batch)
            {
                try
                {
                    handler(row.Message);
                }
                catch (Exception)
                {
                    row.Attempts++;
                    break;
                }

                row.PublishedAt = DateTimeOffset.UtcNow;
                published++;
            }

            return published;
        }
    }
}
