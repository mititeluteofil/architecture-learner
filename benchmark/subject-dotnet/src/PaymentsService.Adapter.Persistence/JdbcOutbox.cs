namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// The relay's view of the <c>outbox</c> table (ADR-0020). It holds the SQL because only this adapter may use the
/// database libraries; the messaging adapter reaches it through a bridge in bootstrap. <see cref="LockBatch"/> and the
/// methods that follow it belong to one transaction, which keeps the row locks until commit.
/// </summary>
public sealed class JdbcOutbox(PaymentsDatabase db)
{
    /// <summary>
    /// An outbox row (<c>Topic</c> and <c>Key</c> say where it goes), with <c>Payload</c> and <c>Headers</c> as JSON text.
    /// </summary>
    public sealed record Row(
        Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload, string Headers,
        DateTimeOffset OccurredAt, string Topic, string Key);

    private const string LockBatchSql = """
        SELECT id, aggregate_type, aggregate_id, event_type, CAST(payload AS text) AS payload,
               CAST(headers AS text) AS headers, occurred_at, topic, message_key
          FROM outbox
         WHERE published_at IS NULL
         ORDER BY occurred_at, id
         LIMIT @limit
           FOR UPDATE SKIP LOCKED
        """;

    private const string UnpublishedOf = """
        SELECT aggregate_id, id
          FROM outbox
         WHERE published_at IS NULL AND aggregate_id = ANY(@aggregateIds)
         ORDER BY aggregate_id, occurred_at, id
        """;

    /// <summary>
    /// Locks up to <paramref name="limit"/> unpublished rows, oldest first, skipping rows another relay holds. A row is only
    /// returned if every older unpublished row of its aggregate is returned too: otherwise another replica may
    /// still be sending that older event, and sending this one now would reorder the aggregate's events.
    /// </summary>
    public List<Row> LockBatch(int limit)
    {
        db.RequireActive("Locking outbox rows");
        var candidates = db.Query(
            LockBatchSql,
            rs => new Row(
                rs.GetGuid(0), rs.GetString(1), rs.GetGuid(2), rs.GetString(3), rs.GetString(4), rs.GetString(5),
                rs.GetFieldValue<DateTimeOffset>(6), rs.GetString(7), rs.GetString(8)),
            ("limit", limit));
        if (candidates.Count == 0)
        {
            return candidates;
        }

        var locked = candidates.Select(r => r.Id).ToHashSet();
        var aggregates = candidates.Select(r => r.AggregateId).Distinct().ToArray();
        var unpublished = new Dictionary<Guid, List<Guid>>();
        db.Query(
            UnpublishedOf,
            rs =>
            {
                var aggregate = rs.GetGuid(0);
                if (!unpublished.TryGetValue(aggregate, out var ids))
                {
                    unpublished[aggregate] = ids = [];
                }

                ids.Add(rs.GetGuid(1));
                return 0;
            },
            ("aggregateIds", aggregates));
        var sendable = new HashSet<Guid>();
        foreach (var ids in unpublished.Values)
        {
            foreach (var id in ids)
            {
                if (!locked.Contains(id))
                {
                    break;
                }

                sendable.Add(id);
            }
        }

        return candidates.Where(r => sendable.Contains(r.Id)).ToList();
    }

    public void MarkPublished(Guid id) =>
        db.Update("UPDATE outbox SET published_at = now() WHERE id = @id", ("id", id));

    public void RecordFailure(Guid id) =>
        db.Update("UPDATE outbox SET attempts = attempts + 1 WHERE id = @id", ("id", id));

    /// <summary>Deletes published rows older than <paramref name="cutoff"/>; unpublished rows are never deleted.</summary>
    public int DeletePublishedBefore(DateTimeOffset cutoff) =>
        db.Update(
            "DELETE FROM outbox WHERE published_at IS NOT NULL AND published_at < @cutoff",
            ("cutoff", cutoff.ToUniversalTime()));
}
