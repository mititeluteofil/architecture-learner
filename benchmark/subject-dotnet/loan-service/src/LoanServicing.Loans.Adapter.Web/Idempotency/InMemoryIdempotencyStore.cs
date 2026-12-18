using System.Collections.Concurrent;

namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>In-memory store; entries expire 24 h after they were saved (ADR-0015).</summary>
public sealed class InMemoryIdempotencyStore(TimeProvider clock) : IIdempotencyStore
{
    internal static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, Stored> _entries = new();

    public IIdempotencyStore.Entry? Find(string key)
    {
        if (!_entries.TryGetValue(key, out var stored))
        {
            return null;
        }

        if (clock.GetUtcNow() >= stored.SavedAt + Ttl)
        {
            _entries.TryRemove(new KeyValuePair<string, Stored>(key, stored));
            return null;
        }

        return stored.Entry;
    }

    public void Save(string key, IIdempotencyStore.Entry entry) =>
        _entries[key] = new Stored(entry, clock.GetUtcNow());

    private sealed record Stored(IIdempotencyStore.Entry Entry, DateTimeOffset SavedAt);
}
