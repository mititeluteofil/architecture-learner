namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Dedupe table for Kafka consumers (ADR-0024). The caller inserts in the same transaction as its work, so a
/// rolled-back message leaves no trace and is processed again on redelivery.
/// </summary>
public sealed class PostgresInbox(PgClient db, TimeProvider clock)
{
    /// <summary>True the first time a message id is seen; false for a duplicate (also when a concurrent insert wins).</summary>
    public bool FirstDelivery(Guid messageId) => db.Execute("""
        INSERT INTO inbox (message_id, received_at) VALUES (@id, @now)
        ON CONFLICT (message_id) DO NOTHING
        """,
        ("id", messageId), ("now", clock.GetUtcNow())) == 1;
}
