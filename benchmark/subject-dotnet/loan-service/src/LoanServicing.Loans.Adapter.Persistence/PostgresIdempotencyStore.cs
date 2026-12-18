namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Table-backed idempotency keys (ADR-0015). The API is plain data: the web adapter's response type is mapped to
/// and from it in the host. Keys expire after 24 h and an expired key can be saved again.
/// </summary>
public sealed class PostgresIdempotencyStore(PgClient db, TimeProvider clock)
{
    internal static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    public sealed record Stored(string RequestHash, int ResponseStatus, string? ResponseBodyJson);

    public Stored? Find(string key) => db.QuerySingleOrDefault("""
        SELECT request_hash, response_status, response_body::text AS body
          FROM idempotency_keys
         WHERE key = @key AND created_at > @cutoff
        """,
        reader => new Stored(reader.GetString(0), reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2)),
        ("key", key), ("cutoff", clock.GetUtcNow() - Ttl));

    /// <summary>Stores the response; fails if a key that has not expired already exists, which rolls the use case back.</summary>
    public void Save(string key, Stored stored)
    {
        var now = clock.GetUtcNow();
        var saved = db.Execute("""
            INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
            VALUES (@key, @hash, @status, CAST(@body AS jsonb), @now)
            ON CONFLICT (key) DO UPDATE
               SET request_hash = EXCLUDED.request_hash, response_status = EXCLUDED.response_status,
                   response_body = EXCLUDED.response_body, created_at = EXCLUDED.created_at
             WHERE idempotency_keys.created_at <= @cutoff
            """,
            ("key", key), ("hash", stored.RequestHash), ("status", stored.ResponseStatus),
            ("body", stored.ResponseBodyJson), ("now", now), ("cutoff", now - Ttl));
        if (saved == 0)
        {
            throw new InvalidOperationException("Idempotency key already in use: " + key);
        }
    }
}
