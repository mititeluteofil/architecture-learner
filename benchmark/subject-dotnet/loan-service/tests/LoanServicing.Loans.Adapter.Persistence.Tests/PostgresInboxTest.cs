using FluentAssertions;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresInboxTest
{
    private readonly PostgresFixture _pg;
    private readonly PostgresInbox _inbox;
    private readonly PostgresOutboxStore _outbox;

    public PostgresInboxTest(PostgresFixture pg)
    {
        _pg = pg;
        _inbox = new PostgresInbox(pg.Db, TimeProvider.System);
        _outbox = pg.OutboxStore();
        pg.EmptyTables();
        pg.Db.Execute("TRUNCATE inbox");
    }

    [Fact]
    public void TheSecondDeliveryOfAMessageIdIsADuplicate()
    {
        var id = Guid.NewGuid();

        _inbox.FirstDelivery(id).Should().BeTrue();
        _inbox.FirstDelivery(id).Should().BeFalse();
        _inbox.FirstDelivery(Guid.NewGuid()).Should().BeTrue();
        _pg.Count("inbox").Should().Be(2);
    }

    [Fact]
    public void AnInboxRowRolledBackWithTheWorkIsNotADuplicateOnRedelivery()
    {
        var id = Guid.NewGuid();

        var failing = () => _pg.Tx.Execute(() =>
        {
            _inbox.FirstDelivery(id).Should().BeTrue();
            throw new InvalidOperationException("the work failed");
        });
        failing.Should().Throw<InvalidOperationException>();

        _inbox.FirstDelivery(id).Should().BeTrue();
    }

    [Fact]
    public void AppendedRowsAreRelayedLikeEvents()
    {
        var id = Guid.NewGuid();
        var loan = Guid.NewGuid();
        _pg.Tx.Execute(() => _outbox.Append(id, "Loan", loan, "loan.PaymentAppliedToLoan.v1",
            $"{{\"loanId\":\"{loan}\"}}", "{\"ce_type\":\"loan.PaymentAppliedToLoan.v1\"}", DateTimeOffset.UtcNow));

        var seen = new List<PostgresOutboxStore.OutboxRow>();
        var published = _outbox.RelayBatch(10, seen.Add);

        published.Should().Be(1);
        var row = seen.Should().ContainSingle().Subject;
        row.Id.Should().Be(id);
        row.AggregateId.Should().Be(loan);
        row.EventType.Should().Be("loan.PaymentAppliedToLoan.v1");
        row.Payload.Should().Contain(loan.ToString());
    }
}
