using FluentAssertions;
using LoanServicing.PaymentsService.Application.Error;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;

namespace LoanServicing.PaymentsService.Adapter.Persistence.Tests;

/// <summary>The payments schema through the adapters, against a real Postgres.</summary>
public class PaymentsPersistenceTest
{
    private static readonly Currency EurCurrency = Currency.Of("EUR");
    private static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);

    private readonly PostgresFixture _db = new();

    public PaymentsPersistenceTest() => _db.Clean();

    private static Money Eur(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), EurCurrency);

    private Payment NewPayment()
    {
        var payment = Payment.Receive(Guid.NewGuid(), Eur("100.00"), new DateOnly(2026, 3, 1));
        _db.InTx(() => _db.Payments.Save(payment));
        return payment;
    }

    private PaymentAllocationSaga NewSaga(Payment payment)
    {
        var saga = PaymentAllocationSaga.Start(payment.Id.Value, payment.LoanId, payment.Amount);
        _db.InTx(() => _db.Sagas.Save(saga));
        return saga;
    }

    private PaymentAllocationSaga Reload(PaymentAllocationSaga saga) => _db.Sagas.FindById(saga.Id)!;

    [Fact]
    public void a_payment_round_trips()
    {
        var payment = NewPayment();

        _db.Payments.FindById(payment.Id.Value).Should().Be(payment);
        _db.Payments.FindById(Guid.NewGuid()).Should().BeNull();
    }

    [Fact]
    public void writes_need_the_surrounding_transaction()
    {
        var payment = Payment.Receive(Guid.NewGuid(), Eur("1.00"), new DateOnly(2026, 3, 1));

        var save = () => _db.Payments.Save(payment);
        save.Should().Throw<InvalidOperationException>().WithMessage("*transaction*");
        var inbox = () => _db.Inbox.FirstDelivery(Guid.NewGuid());
        inbox.Should().Throw<InvalidOperationException>();
        var refunded = () => _db.Messages.PaymentRefunded(payment, Eur("1.00"), RejectionReason.NOT_FOUND);
        refunded.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void a_saga_round_trips_through_every_state()
    {
        var payment = NewPayment();
        var saga = NewSaga(payment);
        Reload(saga).State.Should().Be(new SagaState.Received());
        Reload(saga).Version.Should().Be(1);

        var command = Guid.NewGuid();
        var now = DateTimeOffset.Parse("2026-03-01T10:00:00Z");
        saga = Reload(saga);
        saga.Handle(new SagaInput.Start(command), now, Policy);
        var started = saga;
        _db.InTx(() => _db.Sagas.Save(started));
        Reload(saga).State.Should().Be(new SagaState.AwaitingLoan(command, 1, now + TimeSpan.FromMinutes(5)));
        Reload(saga).Version.Should().Be(2);

        saga = Reload(saga);
        saga.Handle(new SagaInput.LoanApplied(command, Eur("80.00"), Eur("20.00")), now, Policy);
        var pending = saga;
        _db.InTx(() => _db.Sagas.Save(pending));
        Reload(saga).State.Should().Be(new SagaState.RefundPending(
            PaymentAllocationSaga.RefundIdOf(saga.Id), Eur("20.00"), Eur("80.00"), null));

        saga = Reload(saga);
        saga.Handle(new SagaInput.RefundIssued(PaymentAllocationSaga.RefundIdOf(saga.Id)), now, Policy);
        var done = saga;
        _db.InTx(() => _db.Sagas.Save(done));
        Reload(saga).State.Should().Be(new SagaState.Completed(Eur("80.00"), Eur("20.00")));
        _db.Sagas.FindByPaymentId(payment.Id.Value).Should().NotBeNull();
        Reload(saga).Amount.Should().Be(Eur("100.00"));
        Reload(saga).LoanId.Should().Be(payment.LoanId);
    }

    [Fact]
    public void the_other_end_states_round_trip()
    {
        SagaState[] ends =
        [
            new SagaState.Refunded(Eur("100.00"), RejectionReason.CURRENCY_MISMATCH),
            new SagaState.Failed("no reply"),
            new SagaState.Applied(Eur("100.00"), Eur("0.00")),
        ];
        foreach (var end in ends)
        {
            _db.Clean();
            var payment = NewPayment();
            var saga = PaymentAllocationSaga.Reconstitute(
                Guid.NewGuid(), payment.Id.Value, payment.LoanId, payment.Amount, end, 0);
            _db.InTx(() => _db.Sagas.Save(saga));

            Reload(saga).State.Should().Be(end);
        }
    }

    [Fact]
    public void saving_with_a_stale_version_is_a_concurrent_modification_and_writes_nothing()
    {
        var first = NewSaga(NewPayment());
        var a = Reload(first);
        var b = Reload(first);
        // Postgres keeps microseconds, so the test's instants have no finer part.
        var now = DateTimeOffset.UtcNow;
        now = new DateTimeOffset(now.Ticks - now.Ticks % 10, TimeSpan.Zero);
        a.Handle(new SagaInput.Start(Guid.NewGuid()), now, Policy);
        b.Handle(new SagaInput.Start(Guid.NewGuid()), now, Policy);
        _db.InTx(() => _db.Sagas.Save(a));

        var act = () => _db.InTx(() => _db.Sagas.Save(b));

        act.Should().Throw<ConcurrentModification>();
        Reload(first).State.Should().Be(a.State);
        Reload(first).Version.Should().Be(2);
    }

    [Fact]
    public void lock_timed_out_returns_only_awaiting_sagas_past_their_deadline_and_skips_locked_ones()
    {
        var now = DateTimeOffset.Parse("2026-03-01T10:10:00Z");
        var overdue = StartedSaga(now.AddSeconds(-60));
        StartedSaga(now.AddSeconds(60));
        NewSaga(NewPayment());

        var locked = _db.InTx(() => _db.Sagas.LockTimedOut(now, 10));
        locked.Select(s => s.Id).Should().Equal(overdue.Id);

        // A second sweeper does not see what the first holds. Its own call chain must not inherit our transaction.
        _db.InTx(() =>
        {
            _db.Sagas.LockTimedOut(now, 10).Should().HaveCount(1);
            Task<IReadOnlyList<PaymentAllocationSaga>> other;
            using (ExecutionContext.SuppressFlow())
            {
                other = Task.Run(() => _db.InTx(() => _db.Sagas.LockTimedOut(now, 10)));
            }

            other.Wait(TimeSpan.FromSeconds(20)).Should().BeTrue();
            other.Result.Should().BeEmpty();
        });
    }

    /// <summary>A saga in AwaitingLoan whose deadline is <paramref name="deadline"/>.</summary>
    private PaymentAllocationSaga StartedSaga(DateTimeOffset deadline)
    {
        var payment = NewPayment();
        var saga = PaymentAllocationSaga.Reconstitute(
            Guid.NewGuid(), payment.Id.Value, payment.LoanId, payment.Amount,
            new SagaState.AwaitingLoan(Guid.NewGuid(), 1, deadline), 0);
        _db.InTx(() => _db.Sagas.Save(saga));
        return saga;
    }

    [Fact]
    public void refunds_are_queued_once_issued_once_and_failures_are_counted()
    {
        var payment = NewPayment();
        var saga = NewSaga(payment);
        var refundId = PaymentAllocationSaga.RefundIdOf(saga.Id);

        _db.InTx(() =>
        {
            _db.Refunds.Request(refundId, payment.Id.Value, saga.Id, Eur("20.00"));
            _db.Refunds.Request(refundId, payment.Id.Value, saga.Id, Eur("20.00"));
        });
        _db.Count("refunds").Should().Be(1);

        var queued = _db.InTx(() => _db.Refunds.LockRequested(10));
        queued.Should().ContainSingle().Which.Should().Match<IRefundRequests.Refund>(
            r => r.Amount == Eur("20.00") && r.Attempts == 0);

        _db.InTx(() => _db.Refunds.RecordFailure(refundId));
        _db.InTx(() => _db.Refunds.LockRequested(10)).Should().ContainSingle().Which.Attempts.Should().Be(1);

        _db.InTx(() => _db.Refunds.MarkIssued(refundId));
        _db.InTx(() => _db.Refunds.LockRequested(10)).Should().BeEmpty();
        _db.Db.Single("SELECT status FROM refunds", rs => rs.GetString(0)).Should().Be("ISSUED");
        _db.Db.Single("SELECT issued_at IS NOT NULL FROM refunds", rs => rs.GetBoolean(0)).Should().BeTrue();
    }

    [Fact]
    public void the_inbox_accepts_a_message_once_and_rolls_back_with_the_work()
    {
        var id = Guid.NewGuid();

        _db.InTx(() => _db.Inbox.FirstDelivery(id)).Should().BeTrue();
        _db.InTx(() => _db.Inbox.FirstDelivery(id)).Should().BeFalse();

        var rolledBack = Guid.NewGuid();
        var act = () => _db.InTx(() =>
        {
            _db.Inbox.FirstDelivery(rolledBack);
            throw new InvalidOperationException("work failed");
        });
        act.Should().Throw<InvalidOperationException>();
        _db.InTx(() => _db.Inbox.FirstDelivery(rolledBack)).Should().BeTrue("not remembered after the rollback");
    }

    [Fact]
    public void the_loan_view_upserts_and_keeps_the_known_currency()
    {
        var loan = Guid.NewGuid();

        _db.InTx(() => _db.LoanViews.Upsert(loan, "DRAFT", EurCurrency));
        _db.InTx(() => _db.LoanViews.Upsert(loan, "ACTIVE", null));

        _db.LoanViews.Find(loan).Should().Be(new ILoanViews.LoanView(loan, EurCurrency, "ACTIVE"));
        _db.LoanViews.Find(Guid.NewGuid()).Should().BeNull();
    }

    [Fact]
    public void the_idempotency_store_replays_the_first_response_and_forgets_failures()
    {
        var store = _db.IdempotencyStore(_db.Clock);
        var runs = 0;

        var first = store.GetOrStore("k", "h", () =>
        {
            runs++;
            return new IIdempotencyStore.Response(202, "{\"a\":1}");
        });
        var second = store.GetOrStore("k", "h", () =>
        {
            runs++;
            return new IIdempotencyStore.Response(202, "{\"a\":2}");
        });

        // jsonb normalizes whitespace, so compare the replayed body ignoring it.
        second.RequestHash.Should().Be(first.RequestHash);
        second.Response.Status.Should().Be(202);
        second.Response.Body.Should().NotBeNull().And.Subject.Replace(" ", "").Should().Be("{\"a\":1}");
        runs.Should().Be(1);
        var act = () => store.GetOrStore("bad", "h", () => throw new InvalidOperationException("boom"));
        act.Should().Throw<InvalidOperationException>();
        _db.Count("idempotency_keys").Should().Be(1);
    }

    [Fact]
    public void the_relay_view_returns_topic_key_and_keeps_per_aggregate_order()
    {
        var payment = NewPayment();
        _db.InTx(() =>
        {
            _db.Messages.ApplyPaymentToLoan(Guid.NewGuid(), Guid.NewGuid(), payment);
            _db.Messages.PaymentCompleted(payment, Eur("100.00"), Eur("0.00"));
        });

        var rows = _db.InTx(() => _db.Outbox.LockBatch(10));

        rows.Select(r => r.EventType).Should().Equal("loan.ApplyPaymentToLoan.v1", "payment.PaymentCompleted.v1");
        rows.Select(r => r.Topic).Should().Equal("loan.commands.v1", "payment.events.v1");
        rows.Select(r => r.Key).Should().OnlyContain(k => k == payment.LoanId.ToString());

        _db.InTx(() => _db.Outbox.MarkPublished(rows[0].Id));
        _db.InTx(() => _db.Outbox.RecordFailure(rows[1].Id));
        _db.InTx(() => _db.Outbox.LockBatch(10)).Select(r => r.EventType).Should().Equal("payment.PaymentCompleted.v1");
        _db.Outbox.DeletePublishedBefore(DateTimeOffset.UtcNow.AddSeconds(60)).Should().Be(1);
    }
}
