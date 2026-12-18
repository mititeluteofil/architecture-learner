using FluentAssertions;
using static LoanServicing.LoanApplication.Port.Out.IIdempotencyStore;

namespace LoanServicing.LoanAdapterPersistence.Tests;

public class JdbcIdempotencyStoreTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private sealed class MutableClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.Parse("2024-05-01T10:00:00Z", global::System.Globalization.CultureInfo.InvariantCulture);

        public override DateTimeOffset GetUtcNow() => _now;

        internal void Advance(TimeSpan span) => _now += span;
    }

    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly MutableClock _clock = new();
    private readonly JdbcIdempotencyStore _store;

    public JdbcIdempotencyStoreTests()
    {
        _store = new JdbcIdempotencyStore(_jdbc, PostgresSupport.Transaction(), _clock, Ttl);
    }

    private static string NewKey() => "test|" + Guid.NewGuid();

    private static StoredResponse Response(string hash, string? location) => new(hash, 201, location, "{\"id\":\"1\"}");

    [Fact]
    public void a_replay_returns_the_stored_response_without_running_the_action()
    {
        string key = NewKey();
        int runs = 0;
        StoredResponse first = _store.ComputeIfAbsent(key, () =>
        {
            runs++;
            return Response("h1", "/v1/loans/1");
        });
        StoredResponse replay = _store.ComputeIfAbsent(key, () =>
        {
            runs++;
            return Response("other", null);
        });

        runs.Should().Be(1);
        replay.Should().Be(first);
        replay.Location.Should().Be("/v1/loans/1");
        replay.Body.Should().Be("{\"id\":\"1\"}");
    }

    [Fact]
    public void a_missing_location_stays_null()
    {
        string key = NewKey();
        _store.ComputeIfAbsent(key, () => Response("h", null));

        _store.ComputeIfAbsent(key, () => Response("x", "/nope")).Location.Should().BeNull();
    }

    [Fact]
    public void an_expired_key_runs_the_action_again_and_is_overwritten()
    {
        string key = NewKey();
        _store.ComputeIfAbsent(key, () => Response("old", null));
        _clock.Advance(Ttl - TimeSpan.FromSeconds(1));
        _store.ComputeIfAbsent(key, () => Response("never", null)).RequestHash.Should().Be("old");

        _clock.Advance(TimeSpan.FromSeconds(2));
        _store.ComputeIfAbsent(key, () => Response("new", null)).RequestHash.Should().Be("new");
        _store.ComputeIfAbsent(key, () => Response("never", null)).RequestHash.Should().Be("new");
        _jdbc.Single("SELECT count(*) FROM idempotency_keys WHERE key = @k", p => p.Set("k", key), rs => rs.GetInt64(0)).Should().Be(1L);
    }

    [Fact]
    public void a_failing_action_stores_nothing()
    {
        string key = NewKey();

        FluentActions.Invoking(() => _store.ComputeIfAbsent(key, () => throw new InvalidOperationException("boom")))
            .Should().Throw<InvalidOperationException>().WithMessage("boom");

        _store.ComputeIfAbsent(key, () => Response("retry", null)).RequestHash.Should().Be("retry");
    }

    [Fact]
    public async Task concurrent_calls_with_one_key_run_the_action_once()
    {
        string key = NewKey();
        const int callers = 8;
        int runs = 0;
        using var start = new ManualResetEventSlim();
        Task<StoredResponse>[] results = Enumerable.Range(0, callers).Select(_ => Task.Run(() =>
        {
            start.Wait();
            return _store.ComputeIfAbsent(key, () =>
            {
                Interlocked.Increment(ref runs);
                Thread.Sleep(200);
                return Response("h", "/v1/loans/1");
            });
        })).ToArray();
        start.Set();

        StoredResponse[] all = await Task.WhenAll(results);

        all.Should().OnlyContain(r => r.RequestHash == "h");
        runs.Should().Be(1);
    }
}
