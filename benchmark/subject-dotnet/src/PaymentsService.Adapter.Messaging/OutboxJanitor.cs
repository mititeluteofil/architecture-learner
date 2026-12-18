using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>Deletes published outbox rows after 7 days; the relay itself never deletes (ADR-0020).</summary>
public sealed class OutboxJanitor(IOutbox outbox, TimeProvider clock, ILogger<OutboxJanitor> log)
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    internal void ScheduledClean()
    {
        try
        {
            Clean();
        }
        catch (Exception e)
        {
            log.LogWarning("Outbox cleanup failed: {Error}", e.ToString());
        }
    }

    /// <summary>Deletes what was published more than 7 days ago and returns how many rows went.</summary>
    public int Clean()
    {
        var cutoff = clock.GetUtcNow() - Retention;
        var deleted = outbox.DeletePublishedBefore(cutoff);
        if (deleted > 0)
        {
            log.LogInformation("Deleted {Deleted} published outbox rows older than {Cutoff}", deleted, cutoff);
        }

        return deleted;
    }
}
