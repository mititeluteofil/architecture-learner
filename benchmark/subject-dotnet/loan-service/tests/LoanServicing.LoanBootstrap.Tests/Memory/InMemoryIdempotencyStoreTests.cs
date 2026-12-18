using FluentAssertions;
using LoanServicing.LoanBootstrap.Memory;
using static LoanServicing.LoanApplication.Port.Out.IIdempotencyStore;

namespace LoanServicing.LoanBootstrap.Tests.Memory;

public class InMemoryIdempotencyStoreTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly MutableClock _clock = new();
    private readonly InMemoryIdempotencyStore _store;

    public InMemoryIdempotencyStoreTests()
    {
        _store = new InMemoryIdempotencyStore(_clock, Ttl);
    }

    private static StoredResponse Response(string hash) => new(hash, 200, null, "{}");

    [Fact]
    public void second_call_returns_the_stored_response_without_running_the_action()
    {
        int runs = 0;
        StoredResponse first = _store.ComputeIfAbsent("k", () => { runs++; return Response("a"); });
        StoredResponse second = _store.ComputeIfAbsent("k", () => { runs++; return Response("b"); });

        second.Should().BeSameAs(first);
        runs.Should().Be(1);
    }

    [Fact]
    public void different_keys_are_independent()
    {
        _store.ComputeIfAbsent("a", () => Response("a"));

        _store.ComputeIfAbsent("b", () => Response("b")).RequestHash.Should().Be("b");
    }

    [Fact]
    public void entries_expire_after_24_hours()
    {
        _store.ComputeIfAbsent("k", () => Response("old"));

        _clock.Advance(Ttl - TimeSpan.FromSeconds(1));
        _store.ComputeIfAbsent("k", () => Response("new")).RequestHash.Should().Be("old");

        _clock.Advance(TimeSpan.FromSeconds(1));
        _store.ComputeIfAbsent("k", () => Response("new")).RequestHash.Should().Be("new");
    }

    [Fact]
    public void failures_are_not_stored()
    {
        Func<StoredResponse> boom = () => throw new InvalidOperationException("boom");
        FluentActions.Invoking(() => _store.ComputeIfAbsent("k", boom)).Should().Throw<InvalidOperationException>();

        _store.ComputeIfAbsent("k", () => Response("retry")).RequestHash.Should().Be("retry");
    }

    [Fact]
    public async Task concurrent_calls_with_one_key_run_the_action_once()
    {
        const int threads = 16;
        int runs = 0;
        using var start = new ManualResetEventSlim();
        Task<StoredResponse>[] tasks = Enumerable.Range(0, threads)
            .Select(_ => Task.Factory.StartNew(
                () =>
                {
                    start.Wait();
                    return _store.ComputeIfAbsent("k", () =>
                    {
                        Interlocked.Increment(ref runs);
                        Thread.Sleep(50);
                        return Response("a");
                    });
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default))
            .ToArray();
        start.Set();
        StoredResponse[] results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => ReferenceEquals(r, results[0]));
        runs.Should().Be(1);
    }

    private sealed class MutableClock : TimeProvider
    {
        private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        internal void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
