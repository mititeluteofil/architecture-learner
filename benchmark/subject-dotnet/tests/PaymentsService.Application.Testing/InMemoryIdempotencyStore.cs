using LoanServicing.PaymentsService.Application.Port.Out;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private sealed record Stored(IIdempotencyStore.Entry Entry, DateTimeOffset ExpiresAt);

    private readonly Dictionary<string, Stored> _entries = [];
    private readonly Lock _lock = new();
    private readonly TimeProvider _clock;

    public InMemoryIdempotencyStore(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    public IIdempotencyStore.Entry GetOrStore(string key, string requestHash, Func<IIdempotencyStore.Response> firstRequest)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(requestHash);
        ArgumentNullException.ThrowIfNull(firstRequest);
        lock (_lock)
        {
            var now = _clock.GetUtcNow();
            if (_entries.TryGetValue(key, out var existing) && existing.ExpiresAt > now)
            {
                return existing.Entry;
            }

            // An exception from firstRequest leaves the map unchanged.
            var response = firstRequest();
            var stored = new Stored(new IIdempotencyStore.Entry(requestHash, response), now + IIdempotencyStore.Retention);
            _entries[key] = stored;
            return stored.Entry;
        }
    }
}
