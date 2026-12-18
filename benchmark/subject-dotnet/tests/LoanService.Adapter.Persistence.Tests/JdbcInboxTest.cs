using FluentAssertions;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>ADR-0024: the inbox turns a second delivery into a no-op, and only inside the work's own transaction.</summary>
public class JdbcInboxTest
{
    private readonly PostgresFixture _db = new();

    public JdbcInboxTest() => _db.Clean();

    [Fact]
    public void the_first_delivery_is_recorded_and_a_second_one_is_refused()
    {
        var id = Guid.NewGuid();

        _db.InTx(() => _db.Inbox.FirstDelivery(id)).Should().BeTrue();
        _db.InTx(() => _db.Inbox.FirstDelivery(id)).Should().BeFalse();
        _db.Count("inbox").Should().Be(1);
    }

    [Fact]
    public void different_messages_are_independent()
    {
        _db.InTx(() => _db.Inbox.FirstDelivery(Guid.NewGuid())).Should().BeTrue();
        _db.InTx(() => _db.Inbox.FirstDelivery(Guid.NewGuid())).Should().BeTrue();
        _db.Count("inbox").Should().Be(2);
    }

    [Fact]
    public void a_rolled_back_transaction_leaves_no_inbox_row_so_the_redelivery_is_processed()
    {
        var id = Guid.NewGuid();

        var act = () => _db.InTx(() =>
        {
            _db.Inbox.FirstDelivery(id);
            throw new InvalidOperationException("the work failed");
        });

        act.Should().Throw<InvalidOperationException>();
        _db.Count("inbox").Should().Be(0);
        _db.InTx(() => _db.Inbox.FirstDelivery(id)).Should().BeTrue();
    }

    [Fact]
    public void it_refuses_to_run_without_a_transaction()
    {
        var act = () => _db.Inbox.FirstDelivery(Guid.NewGuid());

        act.Should().Throw<InvalidOperationException>();
    }
}
