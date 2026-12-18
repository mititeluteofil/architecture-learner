using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// <c>idempotency_keys</c> table (ADR-0015). Checking the key, running the use case and storing the response are
/// one transaction, so a crash cannot leave a key without its effect or the effect without its key. An advisory
/// lock on the key makes a concurrent call with the same key wait until the first one commits, and then replay.
/// If the first one fails nothing is stored and the waiting call runs the request itself.
/// </summary>
public sealed class JdbcIdempotencyStore(PaymentsDatabase db, TimeProvider clock) : IIdempotencyStore
{
    private sealed record Stored(IIdempotencyStore.Entry Entry, DateTimeOffset CreatedAt);

    public IIdempotencyStore.Entry GetOrStore(string key, string requestHash, Func<IIdempotencyStore.Response> firstRequest)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(requestHash);
        ArgumentNullException.ThrowIfNull(firstRequest);
        return db.InTransaction(() =>
        {
            // Held until commit or rollback; hashtextextended keeps the key's text out of the lock space.
            db.Query("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", _ => 0, ("key", key));
            var now = clock.GetUtcNow();
            var existing = Find(key);
            if (existing is not null)
            {
                if (existing.CreatedAt + IIdempotencyStore.Retention > now)
                {
                    return existing.Entry;
                }

                db.Update("DELETE FROM idempotency_keys WHERE key = @key", ("key", key));
            }

            var response = firstRequest();
            db.Update(
                """
                INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
                VALUES (@key, @hash, @status, CAST(@body AS jsonb), @createdAt)
                """,
                ("key", key),
                ("hash", requestHash),
                ("status", response.Status),
                ("body", response.Body),
                ("createdAt", now.ToUniversalTime()));
            return new IIdempotencyStore.Entry(requestHash, response);
        });
    }

    private Stored? Find(string key) =>
        db.Query(
            """
            SELECT request_hash, response_status, CAST(response_body AS text) AS response_body, created_at
              FROM idempotency_keys WHERE key = @key
            """,
            rs => new Stored(
                new IIdempotencyStore.Entry(
                    rs.GetString(0),
                    new IIdempotencyStore.Response(rs.GetInt32(1), rs.IsDBNull(2) ? null : rs.GetString(2))),
                rs.GetFieldValue<DateTimeOffset>(3)),
            ("key", key)).SingleOrDefault();
}
