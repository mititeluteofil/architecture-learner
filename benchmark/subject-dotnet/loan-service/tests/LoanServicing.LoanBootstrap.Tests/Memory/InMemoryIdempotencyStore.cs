using System.Collections.Concurrent;
using LoanServicing.LoanApplication.Port.Out;
using static LoanServicing.LoanApplication.Port.Out.IIdempotencyStore;

namespace LoanServicing.LoanBootstrap.Memory;

/// <summary>Thread-safe, expiring store (ADR-0015). Test double: production uses the <c>idempotency_keys</c> table (P5).</summary>
public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private sealed record Entry(StoredResponse Response, DateTimeOffset ExpiresAt);

    /// <summary>One lock per key; <c>GetOrAdd</c> of a dictionary may run its factory twice, so it cannot hold the action.</summary>
    private sealed class Slot
    {
        internal Entry? Entry;
    }

    private readonly ConcurrentDictionary<string, Slot> _slots = new();
    private readonly TimeProvider _clock;
    private readonly TimeSpan _ttl;

    public InMemoryIdempotencyStore(TimeProvider clock, TimeSpan ttl)
    {
        _clock = clock;
        _ttl = ttl;
    }

    /// <summary>
    /// The key's lock is held while <paramref name="action"/> runs, so concurrent calls with one key run it once. If
    /// <paramref name="action"/> throws, nothing is stored. An entry is valid until exactly the TTL has passed.
    /// </summary>
    public StoredResponse ComputeIfAbsent(string key, Func<StoredResponse> action)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        Slot slot = _slots.GetOrAdd(key, _ => new Slot());
        lock (slot)
        {
            if (slot.Entry is { } existing && now < existing.ExpiresAt)
            {
                return existing.Response;
            }

            StoredResponse response = action();
            slot.Entry = new Entry(response, now + _ttl);
            return response;
        }
    }
}
