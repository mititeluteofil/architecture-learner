using Microsoft.Extensions.Logging;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary>
/// The outbox (ADR-0020). Unlike loan-service's, each row holds the whole envelope and its topic and key, because
/// payments-service publishes to two topics and a resent command must keep its envelope id.
/// </summary>
public sealed class PostgresOutbox(PgClient db, TransactionTemplate transaction, ILogger<PostgresOutbox> log)
{
    public sealed record OutboxRow(Guid Id, string Topic, string MessageKey, string EventType, string Envelope,
        string Headers, DateTimeOffset OccurredAt, int Attempts);

    /// <summary>Inserts one row in the caller's transaction.</summary>
    public void Append(Guid id, string topic, string messageKey, string eventType, string envelopeJson,
        string headersJson, DateTimeOffset occurredAt) => db.Execute("""
            INSERT INTO outbox (id, topic, message_key, event_type, payload, headers, occurred_at)
            VALUES (@id, @topic, @key, @eventType, CAST(@payload AS jsonb), CAST(@headers AS jsonb), @occurredAt)
            """,
        ("id", id), ("topic", topic), ("key", messageKey), ("eventType", eventType), ("payload", envelopeJson),
        ("headers", headersJson), ("occurredAt", occurredAt));

    /// <summary>
    /// In one transaction: locks up to <paramref name="limit"/> unpublished rows (skipping rows other relays hold),
    /// oldest first, and hands each to the handler. A row is marked published once the handler returns; if the
    /// handler throws, that row's <c>attempts</c> is incremented and the batch stops. Returns the rows published.
    /// </summary>
    public int RelayBatch(int limit, Action<OutboxRow> handler) => transaction.Execute(() =>
    {
        var rows = db.Query("""
            SELECT id, topic, message_key, event_type, payload::text AS payload, headers::text AS headers,
                   occurred_at, attempts
              FROM outbox
             WHERE published_at IS NULL
             ORDER BY occurred_at
             LIMIT @limit
               FOR UPDATE SKIP LOCKED
            """,
            reader => new OutboxRow(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetFieldValue<DateTimeOffset>(6), reader.GetInt32(7)),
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

    /// <summary>Deletes rows published before the cutoff; unpublished rows are never touched.</summary>
    public int DeletePublishedBefore(DateTimeOffset cutoff) =>
        db.Execute("DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < @cutoff",
            ("cutoff", cutoff));
}
