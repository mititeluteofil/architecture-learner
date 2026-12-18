using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// <c>inbox</c> table (ADR-0024). The insert must be in the same transaction as the work it guards, so it refuses
/// to run without one: a committed inbox row with rolled-back work would lose the message.
/// </summary>
public sealed class JdbcInbox(PaymentsDatabase db, TimeProvider clock) : IInbox
{
    private const string Insert = """
        INSERT INTO inbox (message_id, received_at) VALUES (@id, @receivedAt)
        ON CONFLICT (message_id) DO NOTHING
        """;

    /// <summary>Records the message; <c>false</c> means it was seen before and must be skipped.</summary>
    public bool FirstDelivery(Guid messageId)
    {
        db.RequireActive("Writing to the inbox");
        var inserted = db.Update(Insert, ("id", messageId), ("receivedAt", clock.GetUtcNow()));
        return inserted == 1;
    }
}
