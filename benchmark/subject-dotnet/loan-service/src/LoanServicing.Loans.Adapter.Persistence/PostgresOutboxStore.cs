using Microsoft.Extensions.Logging;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>Reads the outbox for the relay (ADR-0020). Rows are never deleted in-line; see <see cref="DeletePublishedBefore"/>.</summary>
public sealed class PostgresOutboxStore(PgClient db, TransactionTemplate transaction,
    ILogger<PostgresOutboxStore> log)
{
    public sealed record OutboxRow(Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload,
        string Headers, DateTimeOffset OccurredAt, int Attempts);

    /// <summary>
    /// In one transaction: locks up to <paramref name="limit"/> unpublished rows (skipping rows other relays hold),
    /// oldest first, and hands each to the handler. A row is marked published once the handler returns; if the
    /// handler throws, that row's <c>attempts</c> is incremented and the batch stops. Returns the rows published.
    /// </summary>
    public int RelayBatch(int limit, Action<OutboxRow> handler) => transaction.Execute(() =>
    {
        var rows = db.Query("""
            SELECT id, aggregate_type, aggregate_id, event_type, payload::text AS payload,
                   headers::text AS headers, occurred_at, attempts
              FROM outbox
             WHERE published_at IS NULL
             ORDER BY occurred_at
             LIMIT @limit
               FOR UPDATE SKIP LOCKED
            """,
            reader => new OutboxRow(reader.GetGuid(0), reader.GetString(1), reader.GetGuid(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetFieldValue<DateTimeOffset>(6), reader.GetInt32(7)),
            ("limit", limit));
        var done = 0;
        foreach (var row in rows)
        {
            try
            {
                handler(row);
            }
            catch (Exception e)
            {
                log.LogWarning("Relaying outbox row {Id} failed (attempt {Attempt}): {Error}", row.Id,
                    row.Attempts + 1, e.Message);
                db.Execute("UPDATE outbox SET attempts = attempts + 1 WHERE id = @id", ("id", row.Id));
                break;
            }

            db.Execute("UPDATE outbox SET published_at = now() WHERE id = @id", ("id", row.Id));
            done++;
        }

        return done;
    });

    /// <summary>
    /// Inserts one row in the caller's transaction. Used for messages that are not domain events (the replies to
    /// commands), so they are as reliable as events are (ADR-0020).
    /// </summary>
    public void Append(Guid id, string aggregateType, Guid aggregateId, string eventType, string payloadJson,
        string headersJson, DateTimeOffset occurredAt) => db.Execute("""
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)
            VALUES (@id, @type, @aggregate, @eventType, CAST(@payload AS jsonb), CAST(@headers AS jsonb),
                    @occurredAt)
            """,
        ("id", id), ("type", aggregateType), ("aggregate", aggregateId), ("eventType", eventType),
        ("payload", payloadJson), ("headers", headersJson), ("occurredAt", occurredAt));

    /// <summary>Deletes rows published before the cutoff; unpublished rows are never touched.</summary>
    public int DeletePublishedBefore(DateTimeOffset cutoff) =>
        db.Execute("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < @cutoff",
            ("cutoff", cutoff));
}
