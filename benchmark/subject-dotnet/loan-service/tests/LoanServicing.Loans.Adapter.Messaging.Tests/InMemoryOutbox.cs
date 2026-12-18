namespace LoanServicing.Loans.Adapter.Messaging.Tests;

/// <summary>Behaves like the Postgres outbox store (same <see cref="IOutboxSource"/> contract) so the relay can be tested alone.</summary>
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

    /// <summary>Simulates the process dying after the broker acked but before the row was marked published.</summary>
    public bool CrashBeforeMark { get; set; }

    public int HandlerCalls { get; private set; }

    public Row Add(Guid aggregateId, string eventType, string payload, DateTimeOffset occurredAt)
    {
        var row = new Row(new OutboxMessage(Guid.NewGuid(), "Loan", aggregateId, eventType, payload, "{}", occurredAt, 0));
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
                HandlerCalls++;
                try
                {
                    handler(row.Message);
                }
                catch (Exception)
                {
                    row.Attempts++;
                    break;
                }

                if (CrashBeforeMark)
                {
                    throw new InvalidOperationException("process crashed before marking " + row.Message.Id);
                }

                row.PublishedAt = DateTimeOffset.UtcNow;
                published++;
            }

            return published;
        }
    }

    public int DeletePublishedBefore(DateTimeOffset cutoff)
    {
        lock (_lock)
        {
            return Rows.RemoveAll(r => r.PublishedAt is not null && r.PublishedAt < cutoff);
        }
    }
}
