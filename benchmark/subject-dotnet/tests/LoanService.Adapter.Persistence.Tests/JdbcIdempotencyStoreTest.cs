using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Application.Port.Out;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

public class JdbcIdempotencyStoreTest
{
    /// <summary>A clock the test moves by hand.</summary>
    private sealed class MovableClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.Parse("2026-03-01T10:00:00Z", CultureInfo.InvariantCulture);

        public override DateTimeOffset GetUtcNow() => _now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public void Advance(TimeSpan duration) => _now += duration;
    }

    private readonly PostgresFixture _db = new();
    private readonly MovableClock _clock = new();
    private readonly IIdempotencyStore _store;

    public JdbcIdempotencyStoreTest()
    {
        _db.Clean();
        _store = _db.IdempotencyStore(_clock);
    }

    private const string InsertOutbox =
        "INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)"
        + " VALUES (gen_random_uuid(), 'Loan', gen_random_uuid(), 't', '{}', '{}', now())";

    private static IIdempotencyStore.Response R(int status, string? body) => new(status, body);

    [Fact]
    public void the_first_request_runs_and_a_replay_returns_the_stored_response_without_running()
    {
        var runs = 0;

        var first = _store.GetOrStore("k1", "hash-a", () =>
        {
            runs++;
            return R(201, "{\"id\":\"abc\"}");
        });
        var replay = _store.GetOrStore("k1", "hash-a", () =>
        {
            runs++;
            return R(500, null);
        });

        runs.Should().Be(1);
        first.Response.Should().Be(R(201, "{\"id\":\"abc\"}"));
        replay.RequestHash.Should().Be("hash-a");
        replay.Response.Status.Should().Be(201);
        replay.Response.Body.Should().Contain("\"id\"").And.Contain("abc");
    }

    [Fact]
    public void a_different_hash_is_returned_so_the_caller_can_reject_the_reuse()
    {
        _store.GetOrStore("k1", "hash-a", () => R(200, null));

        var again = _store.GetOrStore("k1", "hash-b", () => R(200, null));

        again.RequestHash.Should().Be("hash-a");
    }

    [Fact]
    public void a_response_without_a_body_is_stored_and_replayed()
    {
        _store.GetOrStore("k1", "h", () => R(202, null));

        _store.GetOrStore("k1", "h", () => R(500, "x")).Response.Should().Be(R(202, null));
    }

    [Fact]
    public void a_failed_first_request_stores_nothing_and_the_key_can_be_retried()
    {
        var act = () => _store.GetOrStore("k1", "h", () => throw new InvalidOperationException("boom"));
        act.Should().Throw<InvalidOperationException>().WithMessage("boom");
        _db.Count("idempotency_keys").Should().Be(0);

        var retry = _store.GetOrStore("k1", "h", () => R(200, "{}"));

        retry.Response.Status.Should().Be(200);
        _db.Count("idempotency_keys").Should().Be(1);
    }

    [Fact]
    public void the_use_case_and_the_stored_response_commit_or_roll_back_together()
    {
        var act = () => _store.GetOrStore("k1", "h", () =>
        {
            _db.Db.Update(InsertOutbox);
            throw new InvalidOperationException("fails after writing");
        });
        act.Should().Throw<InvalidOperationException>();
        _db.Count("outbox").Should().Be(0, "work of the failed request");

        _store.GetOrStore("k2", "h", () =>
        {
            _db.Db.Update(InsertOutbox);
            return R(200, null);
        });
        _db.Count("outbox").Should().Be(1);
        _db.Count("idempotency_keys").Should().Be(1);
    }

    [Fact]
    public void an_entry_expires_after_24_hours_and_the_key_can_be_used_again()
    {
        _store.GetOrStore("k1", "old", () => R(200, "{\"n\":1}"));

        _clock.Advance(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(59));
        _store.GetOrStore("k1", "new", () => R(200, "{\"n\":2}")).RequestHash.Should().Be("old");

        _clock.Advance(TimeSpan.FromMinutes(2));
        var fresh = _store.GetOrStore("k1", "new", () => R(201, "{\"n\":2}"));

        fresh.RequestHash.Should().Be("new");
        fresh.Response.Status.Should().Be(201);
        _db.Count("idempotency_keys").Should().Be(1);
    }

    [Fact]
    public async Task concurrent_calls_with_the_same_key_wait_for_the_first_and_replay_its_response()
    {
        var runs = 0;
        using var firstRunning = new ManualResetEventSlim();
        using var letFirstFinish = new ManualResetEventSlim();
        try
        {
            var first = Task.Factory.StartNew(() => _store.GetOrStore("k1", "h", () =>
            {
                Interlocked.Increment(ref runs);
                firstRunning.Set();
                letFirstFinish.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
                return R(201, "{\"winner\":\"first\"}");
            }), TaskCreationOptions.LongRunning);
            firstRunning.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
            var second = Task.Factory.StartNew(() => _store.GetOrStore("k1", "h", () =>
            {
                Interlocked.Increment(ref runs);
                return R(201, "{\"winner\":\"second\"}");
            }), TaskCreationOptions.LongRunning);

            Thread.Sleep(500);
            second.IsCompleted.Should().BeFalse("the second call waits for the first");
            letFirstFinish.Set();

            (await first.WaitAsync(TimeSpan.FromSeconds(20))).Response.Status.Should().Be(201);
            (await second.WaitAsync(TimeSpan.FromSeconds(20))).Response.Body.Should().Contain("first");
            runs.Should().Be(1);
        }
        finally
        {
            letFirstFinish.Set();
        }
    }

    [Fact]
    public async Task a_waiting_call_runs_the_request_itself_when_the_first_one_fails()
    {
        using var firstRunning = new ManualResetEventSlim();
        using var letFirstFail = new ManualResetEventSlim();
        try
        {
            var first = Task.Factory.StartNew(() => _store.GetOrStore("k1", "h", () =>
            {
                firstRunning.Set();
                letFirstFail.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
                throw new InvalidOperationException("first fails");
            }), TaskCreationOptions.LongRunning);
            firstRunning.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
            var second = Task.Factory.StartNew(
                () => _store.GetOrStore("k1", "h", () => R(200, "{}")), TaskCreationOptions.LongRunning);

            Thread.Sleep(300);
            letFirstFail.Set();

            var act = () => first.WaitAsync(TimeSpan.FromSeconds(20));
            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("first fails");
            (await second.WaitAsync(TimeSpan.FromSeconds(20))).Response.Status.Should().Be(200);
        }
        finally
        {
            letFirstFail.Set();
        }
    }
}
