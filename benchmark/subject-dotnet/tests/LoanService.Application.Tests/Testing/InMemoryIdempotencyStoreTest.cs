using FluentAssertions;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Application.Testing;

namespace LoanServicing.LoanService.Application.Tests.Testing;

public class InMemoryIdempotencyStoreTest
{
    private readonly MutableClock _clock = new();
    private readonly InMemoryIdempotencyStore _store;

    public InMemoryIdempotencyStoreTest() => _store = new InMemoryIdempotencyStore(_clock);

    [Fact]
    public void second_call_replays_the_first_response_without_running_again()
    {
        var runs = 0;
        var first = _store.GetOrStore("k", "h1", () =>
        {
            runs++;
            return new IIdempotencyStore.Response(201, "{\"a\":1}");
        });
        var second = _store.GetOrStore("k", "h2", () =>
        {
            runs++;
            return new IIdempotencyStore.Response(500, "other");
        });

        runs.Should().Be(1);
        second.Should().Be(first);
        second.RequestHash.Should().Be("h1");
    }

    [Fact]
    public void a_failed_first_request_stores_nothing()
    {
        var act = () => _store.GetOrStore("k", "h", () => throw new InvalidOperationException("boom"));
        act.Should().Throw<InvalidOperationException>();

        _store.Size.Should().Be(0);
        var retry = _store.GetOrStore("k", "h", () => new IIdempotencyStore.Response(200, "ok"));
        retry.Response.Body.Should().Be("ok");
    }

    [Fact]
    public void entries_expire_after_24_hours()
    {
        _store.GetOrStore("k", "h", () => new IIdempotencyStore.Response(200, "old"));

        _clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        _store.GetOrStore("k", "h", () => new IIdempotencyStore.Response(200, "new")).Response.Body.Should().Be("old");

        _clock.Advance(TimeSpan.FromSeconds(1));
        _store.GetOrStore("k", "h", () => new IIdempotencyStore.Response(200, "new")).Response.Body.Should().Be("new");
    }

    [Fact]
    public void expired_entries_of_other_keys_are_dropped()
    {
        _store.GetOrStore("a", "h", () => new IIdempotencyStore.Response(200, "x"));
        _clock.Advance(TimeSpan.FromHours(25));
        _store.GetOrStore("b", "h", () => new IIdempotencyStore.Response(200, "y"));

        _store.Size.Should().Be(1);
    }

    [Fact]
    public async Task concurrent_calls_with_one_key_run_the_request_once()
    {
        const int threads = 8;
        var runs = 0;
        using var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, threads).Select(_ => Task.Run(() =>
        {
            start.Wait();
            return _store.GetOrStore("k", "h", () =>
            {
                Interlocked.Increment(ref runs);
                Thread.Sleep(50);
                return new IIdempotencyStore.Response(201, "once");
            });
        })).ToArray();
        start.Set();
        var results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(e => e.Response.Body == "once");
        runs.Should().Be(1);
    }
}
