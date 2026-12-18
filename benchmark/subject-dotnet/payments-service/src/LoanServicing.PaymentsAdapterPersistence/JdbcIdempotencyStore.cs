using System.Text.Json.Nodes;
using LoanServicing.PaymentsApplication.Port.Out;
using Npgsql;
using NpgsqlTypes;
using static LoanServicing.PaymentsApplication.Port.Out.IIdempotencyStore;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// The <c>idempotency_keys</c> table (ADR-0015). One transaction holds an advisory lock on the key, runs the action
/// (whose own transaction work joins this one) and stores the response, so the stored response and the use case's
/// writes commit or roll back together. <c>response_body</c> holds <c>{"location": ..., "body": ...}</c>, because
/// the table has no column for the Location header. Expired rows are ignored and overwritten, not deleted.
/// </summary>
public sealed class JdbcIdempotencyStore : IIdempotencyStore
{
    private readonly JdbcClient _jdbc;
    private readonly TransactionTemplate _transaction;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _ttl;

    public JdbcIdempotencyStore(JdbcClient jdbc, TransactionTemplate transaction, TimeProvider clock, TimeSpan ttl)
    {
        _jdbc = jdbc;
        _transaction = transaction;
        _clock = clock;
        _ttl = ttl;
    }

    public StoredResponse ComputeIfAbsent(string key, Func<StoredResponse> action)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(action);
        return _transaction.Execute(() =>
        {
            _jdbc.Update("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", p => p.Set("key", key));
            DateTimeOffset now = _clock.GetUtcNow();
            StoredResponse? existing = Find(key, now - _ttl);
            if (existing is not null)
            {
                return existing;
            }

            StoredResponse response = action();
            Store(key, response, now);
            return response;
        });
    }

    private StoredResponse? Find(string key, DateTimeOffset notBefore)
    {
        List<StoredResponse> found = _jdbc.Query(
            """
            SELECT request_hash, response_status, response_body::text AS response_body
            FROM idempotency_keys WHERE key = @key AND created_at > @notBefore
            """,
            p => p.Set("key", key).Set("notBefore", notBefore.UtcDateTime),
            rs =>
            {
                JsonNode envelope = JsonText.Read(rs.GetString(rs.GetOrdinal("response_body")))!;
                JsonNode? location = envelope["location"];
                return new StoredResponse(
                    rs.GetString(rs.GetOrdinal("request_hash")),
                    rs.GetInt32(rs.GetOrdinal("response_status")),
                    location is null ? null : location.GetValue<string>(),
                    JsonText.Compact(envelope["body"]));
            });
        return found.Count == 0 ? null : found[0];
    }

    private void Store(string key, StoredResponse response, DateTimeOffset now)
    {
        var envelope = new JsonObject
        {
            ["location"] = response.Location,
            ["body"] = JsonText.Read(response.Body),
        };
        _jdbc.Update(
            """
            INSERT INTO idempotency_keys (key, request_hash, response_status, response_body, created_at)
            VALUES (@key, @hash, @status, @body, @now)
            ON CONFLICT (key) DO UPDATE SET request_hash = EXCLUDED.request_hash,
                response_status = EXCLUDED.response_status, response_body = EXCLUDED.response_body,
                created_at = EXCLUDED.created_at
            """,
            p =>
            {
                p.Set("key", key).Set("hash", response.RequestHash).Set("status", response.Status);
                p.Add(new NpgsqlParameter("body", NpgsqlDbType.Jsonb) { Value = JsonText.Compact(envelope) });
                p.Set("now", now.UtcDateTime);
            });
    }
}
