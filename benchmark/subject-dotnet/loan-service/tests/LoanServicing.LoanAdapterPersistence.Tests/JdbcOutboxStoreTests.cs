using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;

namespace LoanServicing.LoanAdapterPersistence.Tests;

public class JdbcOutboxStoreTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2024-05-01T10:00:00Z", global::System.Globalization.CultureInfo.InvariantCulture);

    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly JdbcOutboxStore _store;

    public JdbcOutboxStoreTests()
    {
        _store = new JdbcOutboxStore(_jdbc, PostgresSupport.Transaction());
        _jdbc.Update("TRUNCATE outbox");
    }

    private Guid Insert(Guid loan, int second, string type)
    {
        var id = Guid.NewGuid();
        _jdbc.Update(
            """
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, occurred_at)
            VALUES (@id, 'loan', @loan, @type, '{}'::jsonb, @at)
            """,
            p => p.Set("id", id).Set("loan", loan).Set("type", type).Set("at", T0.AddSeconds(second).UtcDateTime));
        return id;
    }

    private bool Published(Guid id) =>
        _jdbc.Single("SELECT published_at IS NOT NULL FROM outbox WHERE id = @id", p => p.Set("id", id), rs => rs.GetBoolean(0));

    [Fact]
    public void published_messages_are_marked_and_not_offered_again()
    {
        var loan = Guid.NewGuid();
        Guid first = Insert(loan, 1, "a");
        Guid second = Insert(loan, 2, "b");

        var seen = new List<Guid>();
        _store.RelayBatch(100, (messages, outcomes) =>
        {
            foreach (IOutboxStore.OutboxMessage m in messages)
            {
                seen.Add(m.Id);
                outcomes.Published(m.Id);
            }
        });
        seen.Should().Equal(first, second);
        Published(first).Should().BeTrue();

        var again = new List<Guid>();
        _store.RelayBatch(100, (messages, outcomes) => again.AddRange(messages.Select(m => m.Id)));
        again.Should().BeEmpty();
    }

    [Fact]
    public void failures_count_an_attempt_and_stay_unpublished()
    {
        Guid id = Insert(Guid.NewGuid(), 1, "a");
        _store.RelayBatch(100, (messages, outcomes) => outcomes.Failed(id));
        Published(id).Should().BeFalse();

        var attempts = new List<int>();
        _store.RelayBatch(100, (messages, outcomes) => attempts.AddRange(messages.Select(m => m.Attempts)));
        attempts.Should().Equal(1);
    }

    [Fact]
    public void a_handler_that_throws_commits_nothing()
    {
        Guid id = Insert(Guid.NewGuid(), 1, "a");

        FluentActions.Invoking(() => _store.RelayBatch(100, (messages, outcomes) =>
        {
            outcomes.Published(id);
            throw new InvalidOperationException("crash after send");
        })).Should().Throw<InvalidOperationException>();

        Published(id).Should().BeFalse();
    }

    [Fact]
    public async Task a_second_relay_cannot_overtake_a_loan_whose_earlier_message_is_held()
    {
        var loanA = Guid.NewGuid();
        var loanB = Guid.NewGuid();
        Guid a1 = Insert(loanA, 1, "a1");
        Guid a2 = Insert(loanA, 3, "a2");
        Guid b1 = Insert(loanB, 2, "b1");

        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        // Relay 1 takes only the oldest row (a1) and keeps it locked.
        Task first = Task.Run(() => _store.RelayBatch(1, (messages, outcomes) =>
        {
            messages.Select(m => m.Id).Should().Equal(a1);
            holding.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            outcomes.Published(a1);
        }));
        holding.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();

        // Relay 2 skips the locked a1; a2 must be held back with it, but loan B is free to go.
        var offered = new List<Guid>();
        _store.RelayBatch(100, (messages, outcomes) => offered.AddRange(messages.Select(m => m.Id)));
        offered.Should().Equal(b1);

        release.Set();
        await first.WaitAsync(TimeSpan.FromSeconds(10));

        var later = new List<Guid>();
        _store.RelayBatch(100, (messages, outcomes) => later.AddRange(messages.Select(m => m.Id)));
        later.Should().Contain(a2).And.NotContain(a1);
    }

    [Fact]
    public void rows_beyond_the_batch_limit_hold_back_their_loans_later_rows()
    {
        var loan = Guid.NewGuid();
        var other = Guid.NewGuid();
        Guid first = Insert(loan, 1, "first");
        Insert(other, 2, "other");
        Insert(loan, 3, "third");

        // The batch is {first, other}; "third" has "first" in the batch, so it is simply not selected (limit).
        var offered = new List<Guid>();
        _store.RelayBatch(2, (messages, outcomes) => offered.AddRange(messages.Select(m => m.Id)));
        offered.Should().HaveCount(2).And.Contain(first);
    }

    [Fact]
    public void deletes_only_old_published_rows()
    {
        Guid oldPublished = Insert(Guid.NewGuid(), 1, "old");
        Guid freshPublished = Insert(Guid.NewGuid(), 2, "fresh");
        Guid unpublished = Insert(Guid.NewGuid(), 3, "pending");
        _jdbc.Update("UPDATE outbox SET published_at = @at WHERE id = @id", p => p.Set("id", oldPublished).Set("at", T0.AddDays(-8).UtcDateTime));
        _jdbc.Update("UPDATE outbox SET published_at = @at WHERE id = @id", p => p.Set("id", freshPublished).Set("at", T0.AddDays(-6).UtcDateTime));

        int deleted = _store.DeletePublishedBefore(T0.AddDays(-7));

        deleted.Should().Be(1);
        List<Guid> left = _jdbc.Query("SELECT id FROM outbox", null, rs => rs.GetGuid(0));
        left.Should().BeEquivalentTo([freshPublished, unpublished]);
    }
}
