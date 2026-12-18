using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Deletes rows published more than 7 days ago (ADR-0020); the relay itself never deletes.</summary>
public sealed class OutboxJanitor
{
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private readonly IOutboxStore _store;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    public OutboxJanitor(IOutboxStore store, TimeProvider clock, ILogger<OutboxJanitor>? log = null)
    {
        _store = store;
        _clock = clock;
        _log = log ?? NullLogger<OutboxJanitor>.Instance;
    }

    public void Clean()
    {
        try
        {
            DateTimeOffset cutoff = _clock.GetUtcNow() - Retention;
            int deleted = _store.DeletePublishedBefore(cutoff);
            if (deleted > 0)
            {
                _log.LogInformation("Deleted {Count} outbox rows published before {Cutoff:O}", deleted, cutoff);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogWarning(e, "Outbox cleanup failed; it will be retried");
        }
    }
}
