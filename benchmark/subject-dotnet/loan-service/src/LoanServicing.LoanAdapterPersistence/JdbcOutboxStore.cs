using LoanServicing.LoanApplication.Port.Out;
using static LoanServicing.LoanApplication.Port.Out.IOutboxStore;

namespace LoanServicing.LoanAdapterPersistence;

/// <summary>The relay's side of the outbox (ADR-0020): lock a batch, report outcomes, commit.</summary>
public sealed class JdbcOutboxStore : IOutboxStore
{
    private readonly JdbcClient _jdbc;
    private readonly TransactionTemplate _transaction;

    public JdbcOutboxStore(JdbcClient jdbc, TransactionTemplate transaction)
    {
        _jdbc = jdbc;
        _transaction = transaction;
    }

    public void RelayBatch(int limit, BatchHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _transaction.Execute(() =>
        {
            IReadOnlyList<OutboxMessage> messages = Lock(limit);
            if (messages.Count > 0)
            {
                handler(messages, new Outcomes(_jdbc));
            }
        });
    }

    /// <summary>
    /// <c>SKIP LOCKED</c> lets replicas take different rows, but a second relay could then send a loan's later
    /// event while the first still holds its earlier one. So rows are dropped when an earlier unpublished row of
    /// the same loan is outside this batch (held by someone else, or beyond the limit).
    /// </summary>
    private List<OutboxMessage> Lock(int limit)
    {
        List<OutboxMessage> batch = _jdbc.Query(
            """
            SELECT id, aggregate_type, aggregate_id, event_type, payload::text AS payload, occurred_at, attempts
            FROM outbox WHERE published_at IS NULL
            ORDER BY occurred_at LIMIT @limit FOR UPDATE SKIP LOCKED
            """,
            p => p.Set("limit", limit),
            rs => new OutboxMessage(
                LoanRowMapper.Get<Guid>(rs, "id"),
                rs.GetString(rs.GetOrdinal("aggregate_type")),
                LoanRowMapper.Get<Guid>(rs, "aggregate_id"),
                rs.GetString(rs.GetOrdinal("event_type")),
                rs.GetString(rs.GetOrdinal("payload")),
                LoanRowMapper.Get<DateTimeOffset>(rs, "occurred_at"),
                LoanRowMapper.Get<int>(rs, "attempts")));
        if (batch.Count == 0)
        {
            return batch;
        }

        Guid[] ids = batch.Select(m => m.Id).ToArray();
        HashSet<Guid> blocked = _jdbc.Query(
            """
            SELECT o.id FROM outbox o WHERE o.id = ANY(@ids) AND EXISTS (
                SELECT 1 FROM outbox e
                WHERE e.aggregate_id = o.aggregate_id AND e.published_at IS NULL
                  AND e.occurred_at < o.occurred_at AND e.id <> ALL(@ids))
            """,
            p => p.Set("ids", ids),
            rs => LoanRowMapper.Get<Guid>(rs, "id")).ToHashSet();
        return batch.Where(m => !blocked.Contains(m.Id)).ToList();
    }

    public int DeletePublishedBefore(DateTimeOffset cutoff) =>
        _jdbc.Update(
            "DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < @cutoff",
            p => p.Set("cutoff", cutoff.UtcDateTime));

    private sealed class Outcomes : IOutcomes
    {
        private readonly JdbcClient _jdbc;

        internal Outcomes(JdbcClient jdbc)
        {
            _jdbc = jdbc;
        }

        public void Published(Guid messageId) =>
            _jdbc.Update("UPDATE outbox SET published_at = now() WHERE id = @id", p => p.Set("id", messageId));

        public void Failed(Guid messageId) =>
            _jdbc.Update("UPDATE outbox SET attempts = attempts + 1 WHERE id = @id", p => p.Set("id", messageId));
    }
}
