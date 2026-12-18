using LoanServicing.PaymentsApplication.Port.Out;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// The <c>inbox</c> table (ADR-0024). The insert runs in the caller's transaction. Two deliveries racing on one id
/// serialise on the primary key: the second waits for the first to commit, then inserts nothing.
/// </summary>
public sealed class JdbcInbox : IInbox
{
    private readonly JdbcClient _jdbc;
    private readonly TimeProvider _clock;

    public JdbcInbox(JdbcClient jdbc, TimeProvider clock)
    {
        _jdbc = jdbc;
        _clock = clock;
    }

    public bool FirstTime(Guid messageId) =>
        _jdbc.Update(
            "INSERT INTO inbox (message_id, received_at) VALUES (@id, @now) ON CONFLICT (message_id) DO NOTHING",
            p => p.Set("id", messageId).Set("now", _clock.GetUtcNow().UtcDateTime)) == 1;
}
