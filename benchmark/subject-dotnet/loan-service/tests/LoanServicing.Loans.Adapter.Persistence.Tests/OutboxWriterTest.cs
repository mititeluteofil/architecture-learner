using FluentAssertions;
using LoanServicing.Loans.Domain.Event;
using static LoanServicing.Loans.Adapter.Persistence.Tests.PersistenceFixtures;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class OutboxWriterTest
{
    private readonly PostgresFixture _pg;

    public OutboxWriterTest(PostgresFixture pg)
    {
        _pg = pg;
        pg.EmptyTables();
    }

    [Fact]
    public void EventsFromOneCommandKeepTheirOrderEvenWithTheSameClockReading()
    {
        var loan = DraftLoan();
        var events = new List<LoanEvent>(loan.PullEvents());
        loan.Activate(new DateOnly(2029, 12, 1));
        events.AddRange(loan.PullEvents());
        // 2030-01-01T10:00:00.1234567Z: finer than the microseconds the column keeps.
        var frozen = new FixedClock(new DateTimeOffset(2030, 1, 1, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_567));

        new OutboxWriter(_pg.Db, frozen, Serializer()).Publish(events);

        var types = _pg.Db.Query("SELECT event_type FROM outbox ORDER BY occurred_at", r => r.GetString(0));
        types.Should().Equal("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
        events[1].Should().BeOfType<LoanActivated>();
        var rows = _pg.Db.Query("SELECT aggregate_type, aggregate_id, published_at, attempts FROM outbox",
            r => (Type: r.GetString(0), Aggregate: r.GetGuid(1), Published: r.IsDBNull(2), Attempts: r.GetInt32(3)));
        rows.Should().HaveCount(2).And.AllSatisfy(row =>
        {
            row.Type.Should().Be("Loan");
            row.Aggregate.Should().Be(loan.Id.Value);
            row.Published.Should().BeTrue();
            row.Attempts.Should().Be(0);
        });
    }
}
