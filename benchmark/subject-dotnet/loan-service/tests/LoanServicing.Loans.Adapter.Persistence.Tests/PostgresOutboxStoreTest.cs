using FluentAssertions;
using static LoanServicing.Loans.Adapter.Persistence.Tests.PersistenceFixtures;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresOutboxStoreTest
{
    private readonly PostgresFixture _pg;
    private readonly PostgresOutboxStore _store;

    public PostgresOutboxStoreTest(PostgresFixture pg)
    {
        _pg = pg;
        _store = pg.OutboxStore();
        pg.EmptyTables();
    }

    private Guid Insert(DateTimeOffset occurredAt, DateTimeOffset? publishedAt)
    {
        var id = Guid.NewGuid();
        _pg.Db.Execute("""
            INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at,
                                published_at)
            VALUES (@id, 'Loan', @agg, 'loan.LoanOriginated.v1', CAST('{"a":1}' AS jsonb), CAST('{}' AS jsonb), @at, @pub)
            """,
            ("id", id), ("agg", Guid.NewGuid()), ("at", occurredAt), ("pub", publishedAt));
        return id;
    }

    [Fact]
    public void BatchIsOldestFirstAndMarksRowsPublished()
    {
        var now = DateTimeOffset.UtcNow;
        var newest = Insert(now, null);
        var oldest = Insert(now.AddSeconds(-20), null);
        var middle = Insert(now.AddSeconds(-10), null);
        var seen = new List<Guid>();

        var published = _store.RelayBatch(100, row => seen.Add(row.Id));

        published.Should().Be(3);
        seen.Should().Equal(oldest, middle, newest);
        _pg.Count("outbox WHERE published_at IS NOT NULL").Should().Be(3);
        _store.RelayBatch(100, row => seen.Add(row.Id)).Should().Be(0);
    }

    [Fact]
    public void AFailedSendIncrementsAttemptsAndStopsTheBatch()
    {
        var now = DateTimeOffset.UtcNow;
        var first = Insert(now.AddSeconds(-30), null);
        var second = Insert(now.AddSeconds(-20), null);
        var third = Insert(now.AddSeconds(-10), null);

        var published = _store.RelayBatch(100, row =>
        {
            if (row.Id == second)
            {
                throw new InvalidOperationException("broker down");
            }
        });

        published.Should().Be(1);
        Attempts(first).Should().Be(0);
        Attempts(second).Should().Be(1);
        Attempts(third).Should().Be(0);
        IsPublished(first).Should().BeTrue();
        IsPublished(second).Should().BeFalse();
        IsPublished(third).Should().BeFalse();
    }

    [Fact]
    public void RowsLockedByAnotherRelayAreSkipped()
    {
        var locked = Insert(DateTimeOffset.UtcNow.AddSeconds(-10), null);
        var free = Insert(DateTimeOffset.UtcNow, null);
        var seenByOther = new List<Guid>();

        var published = _store.RelayBatch(1, _ =>
        {
            // While this relay holds the oldest row, a second relay gets the next one instead of waiting.
            seenByOther.AddRange(SecondRelayRows());
        });

        published.Should().Be(1);
        seenByOther.Should().Equal(free).And.NotContain(locked);
    }

    // The second relay runs on its own thread. The ambient transaction is an AsyncLocal that flows to new threads
    // (Spring's ThreadLocal does not), so the flow is suppressed to keep that thread out of this relay's transaction.
    private List<Guid> SecondRelayRows()
    {
        var ids = new List<Guid>();
        var other = _pg.OutboxStore();
        Thread thread;
        using (ExecutionContext.SuppressFlow())
        {
            thread = new Thread(() => other.RelayBatch(100, row => ids.Add(row.Id)));
            thread.Start();
        }

        thread.Join(TimeSpan.FromSeconds(10));
        return ids;
    }

    [Fact]
    public void JanitorQueryDeletesOnlyOldPublishedRows()
    {
        var now = DateTimeOffset.UtcNow;
        var oldPublished = Insert(now.AddDays(-10), now.AddDays(-9));
        var recentPublished = Insert(now.AddDays(-2), now.AddDays(-1));
        var oldUnpublished = Insert(now.AddDays(-10), null);

        var deleted = _store.DeletePublishedBefore(now.AddDays(-7));

        deleted.Should().Be(1);
        var remaining = _pg.Db.Query("SELECT id FROM outbox", r => r.GetGuid(0));
        remaining.Should().BeEquivalentTo([recentPublished, oldUnpublished]).And.NotContain(oldPublished);
    }

    [Fact]
    public void RelayedRowCarriesTheWrittenEvent()
    {
        var loan = DraftLoan();
        new OutboxWriter(_pg.Db, TimeProvider.System, Serializer()).Publish(loan.PullEvents());
        var rows = new List<PostgresOutboxStore.OutboxRow>();

        _store.RelayBatch(10, rows.Add);

        var row = rows.Should().ContainSingle().Subject;
        row.AggregateId.Should().Be(loan.Id.Value);
        row.EventType.Should().Be("loan.LoanOriginated.v1");
        row.Payload.Should().Contain(loan.Id.ToString());
    }

    private int Attempts(Guid id) =>
        _pg.Db.Query("SELECT attempts FROM outbox WHERE id = @id", r => r.GetInt32(0), ("id", id)).Single();

    private bool IsPublished(Guid id) =>
        _pg.Db.Query("SELECT published_at IS NOT NULL FROM outbox WHERE id = @id", r => r.GetBoolean(0), ("id", id))
            .Single();
}
