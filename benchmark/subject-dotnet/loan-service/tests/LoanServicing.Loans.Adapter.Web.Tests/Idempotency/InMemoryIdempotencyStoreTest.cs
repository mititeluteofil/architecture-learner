using FluentAssertions;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web.Idempotency;

public class InMemoryIdempotencyStoreTest
{
    private readonly MutableClock _clock = new();
    private readonly InMemoryIdempotencyStore _store;

    public InMemoryIdempotencyStoreTest() => _store = new InMemoryIdempotencyStore(_clock);

    [Fact]
    public void EntryIsFoundBeforeExpiry()
    {
        _store.Save("k", new IIdempotencyStore.Entry("h", new OkResult()));
        _clock.Now += InMemoryIdempotencyStore.Ttl - TimeSpan.FromSeconds(1);

        _store.Find("k").Should().NotBeNull();
    }

    [Fact]
    public void EntryExpiresAfter24Hours()
    {
        _store.Save("k", new IIdempotencyStore.Entry("h", new OkResult()));
        _clock.Now += TimeSpan.FromHours(24);

        _store.Find("k").Should().BeNull();
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
