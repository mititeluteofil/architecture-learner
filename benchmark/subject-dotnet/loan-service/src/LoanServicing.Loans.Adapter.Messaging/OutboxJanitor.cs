using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>Deletes published outbox rows once they are older than the retention (7 days).</summary>
public sealed class OutboxJanitor(IOutboxSource source, TimeProvider clock, ILogger<OutboxJanitor>? log = null)
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private readonly ILogger _log = log ?? NullLogger<OutboxJanitor>.Instance;

    public int Purge()
    {
        var deleted = source.DeletePublishedBefore(clock.GetUtcNow() - Retention);
        if (deleted > 0)
        {
            _log.LogInformation("Deleted {Count} published outbox row(s)", deleted);
        }

        return deleted;
    }
}
