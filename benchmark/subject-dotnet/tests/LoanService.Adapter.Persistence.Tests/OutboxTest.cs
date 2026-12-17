using FluentAssertions;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary><see cref="OutboxWriter"/> (the rows) and <see cref="JdbcOutbox"/> (locking, order, bookkeeping).</summary>
public class OutboxTest
{
    private readonly PostgresFixture _db = new();

    public OutboxTest() => _db.Clean();

    private void Write(params LoanEvent[] events) => _db.InTx(() => _db.OutboxWriter.Publish(events));

    private static LoanEvent Originated(LoanId id)
    {
        var loan = Loans.Draft();
        return new LoanOriginated(id, loan.Borrower, loan.Principal, loan.Rate, loan.Term);
    }

    private static LoanEvent Activated(LoanId id) => new LoanActivated(id, new DateOnly(2025, 1, 10));

    private List<JdbcOutbox.Row> Lock(int limit) => _db.InTx(() => _db.Outbox.LockBatch(limit));

    [Fact]
    public void events_become_ordered_rows_with_their_type_and_data()
    {
        var id = LoanId.NewId();
        Write(Originated(id), Activated(id));

        var rows = Lock(10);

        rows.Select(r => r.EventType).Should().Equal("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
        rows.Select(r => r.AggregateId).Should().OnlyContain(a => a == id.Value);
        rows.Select(r => r.AggregateType).Should().OnlyContain(a => a == "Loan");
        rows[1].Payload.Should().Contain(id.Value.ToString()).And.Contain("2025-01-10");
        rows[0].Headers.Should().Be("{}");
        rows[0].OccurredAt.Should().BeBefore(rows[1].OccurredAt);
    }

    [Fact]
    public void events_written_in_one_transaction_keep_distinct_occurrence_times()
    {
        var id = LoanId.NewId();
        LoanEvent first = new PaymentApplied(
            id, Loans.PaymentId(), Loans.EurAmount("1.00"), Loans.EurAmount("0.00"), new DateOnly(2025, 2, 1));
        var second = Activated(id);
        Write(first, second, first, second);

        var times = _db.Db.Query("SELECT occurred_at FROM outbox ORDER BY occurred_at, id", rs => rs.GetFieldValue<DateTimeOffset>(0));

        times.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void writing_outside_a_transaction_is_refused()
    {
        var id = LoanId.NewId();
        var act = () => _db.OutboxWriter.Publish([Activated(id)]);
        act.Should().Throw<InvalidOperationException>();
        _db.Count("outbox").Should().Be(0);
    }

    [Fact]
    public void a_rolled_back_transaction_leaves_no_rows()
    {
        var id = LoanId.NewId();
        var act = () => _db.InTx(() =>
        {
            _db.OutboxWriter.Publish([Activated(id)]);
            throw new InvalidOperationException("boom");
        });
        act.Should().Throw<InvalidOperationException>().WithMessage("boom");
        _db.Count("outbox").Should().Be(0);
    }

    [Fact]
    public void a_single_relay_gets_every_row_oldest_first()
    {
        var x = LoanId.NewId();
        var y = LoanId.NewId();
        Write(Originated(x));
        Write(Originated(y));
        Write(Activated(x));

        var rows = Lock(100);

        rows.Select(r => r.AggregateId).Should().Equal(x.Value, y.Value, x.Value);
    }

    [Fact]
    public void the_limit_caps_the_batch()
    {
        var x = LoanId.NewId();
        Write(Originated(x), Activated(x));
        Lock(1).Should().HaveCount(1);
    }

    [Fact]
    public async Task a_second_session_skips_locked_rows_and_holds_back_the_later_events_of_the_same_loan()
    {
        var x = LoanId.NewId();
        var y = LoanId.NewId();
        Write(Originated(x));
        Write(Originated(y));
        Write(Activated(x));
        // Order: x1, y1, x2.

        using var locked = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        try
        {
            var first = Task.Factory.StartNew(() => _db.Db.InTransaction(() =>
            {
                var rows = _db.Outbox.LockBatch(1);
                locked.Set();
                release.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
                return rows;
            }), TaskCreationOptions.LongRunning);
            locked.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();

            var second = Lock(100);

            release.Set();
            var firstRows = await first;
            firstRows.Select(r => r.EventType).Should().Equal("loan.LoanOriginated.v1");
            firstRows[0].AggregateId.Should().Be(x.Value);
            // x1 is locked by the first session, so x2 must wait for it; y1 does not depend on it.
            second.Select(r => r.AggregateId).Should().Equal(y.Value);
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public void published_rows_are_not_selected_again_and_failures_are_counted()
    {
        var x = LoanId.NewId();
        Write(Originated(x), Activated(x));
        var rows = Lock(10);

        _db.InTx(() =>
        {
            _db.Outbox.MarkPublished(rows[0].Id);
            _db.Outbox.RecordFailure(rows[1].Id);
            _db.Outbox.RecordFailure(rows[1].Id);
        });

        var remaining = Lock(10);
        remaining.Select(r => r.Id).Should().Equal(rows[1].Id);
        _db.Db.Single("SELECT attempts FROM outbox WHERE id = @id", rs => rs.GetInt32(0), ("id", rows[1].Id)).Should().Be(2);
        _db.Db.Single("SELECT published_at IS NOT NULL FROM outbox WHERE id = @id", rs => rs.GetBoolean(0), ("id", rows[0].Id))
            .Should().BeTrue();
    }

    [Fact]
    public void a_rolled_back_batch_leaves_rows_unpublished()
    {
        var x = LoanId.NewId();
        Write(Originated(x));
        var id = Lock(10)[0].Id;

        var act = () => _db.InTx(() =>
        {
            _db.Outbox.MarkPublished(id);
            throw new InvalidOperationException("crash before commit");
        });
        act.Should().Throw<InvalidOperationException>();

        Lock(10).Should().HaveCount(1);
    }

    [Fact]
    public void deleting_removes_only_old_published_rows()
    {
        var x = LoanId.NewId();
        Write(Originated(x), Activated(x));
        var rows = Lock(10);
        _db.Db.Update("UPDATE outbox SET published_at = now() - interval '8 days' WHERE id = @id", ("id", rows[0].Id));
        Write(Activated(LoanId.NewId()));
        _db.Db.Update("UPDATE outbox SET published_at = now() WHERE id = @id", ("id", rows[1].Id));

        var deleted = _db.Outbox.DeletePublishedBefore(DateTimeOffset.UtcNow.AddSeconds(-7 * 24 * 3600));

        deleted.Should().Be(1);
        _db.Count("outbox").Should().Be(2);
    }

    [Fact]
    public void a_join_of_nested_transactions_that_fails_rolls_the_outer_one_back()
    {
        var id = LoanId.NewId();
        var act = () => _db.InTx(() =>
        {
            _db.OutboxWriter.Publish([Activated(id)]);
            try
            {
                _db.InTx(() => throw new InvalidOperationException("inner"));
            }
            catch (InvalidOperationException)
            {
                // swallowed: the outer commit must still refuse
            }
        });
        act.Should().Throw<InvalidOperationException>().WithMessage("*rollback-only*");
        _db.Count("outbox").Should().Be(0);
    }
}
