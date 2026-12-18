using FluentAssertions;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class PaymentsPersistenceTest
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateTimeOffset Now = new(2030, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);

    private readonly PostgresFixture _pg;
    private readonly FixedClock _clock = new(Now);
    private readonly PostgresPaymentRepository _payments;
    private readonly PostgresSagaRepository _sagas;
    private readonly PostgresRefundRepository _refunds;
    private readonly PostgresLoanViewRepository _views;
    private readonly PostgresInbox _inbox;
    private readonly PostgresOutbox _outbox;

    public PaymentsPersistenceTest(PostgresFixture pg)
    {
        _pg = pg;
        _payments = new PostgresPaymentRepository(pg.Db);
        _sagas = new PostgresSagaRepository(pg.Db, _clock);
        _refunds = new PostgresRefundRepository(pg.Db);
        _views = new PostgresLoanViewRepository(pg.Db);
        _inbox = new PostgresInbox(pg.Db, _clock);
        _outbox = pg.Outbox();
        pg.EmptyTables();
    }

    private static Money EurAmount(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private Payment StoredPayment(string key)
    {
        var payment = new Payment(PaymentId.NewId(), new LoanId(Guid.NewGuid()), EurAmount("150.50"),
            new DateOnly(2030, 1, 15), key, "hash-" + key, Now);
        _payments.Insert(payment);
        return payment;
    }

    private PaymentAllocationSaga StoredSaga(Payment payment)
    {
        var saga = PaymentAllocationSaga.Begin(payment.Id, payment.LoanId, payment.Amount);
        _sagas.Insert(saga);
        return saga;
    }

    private PaymentAllocationSaga StartedSaga(string key, DateTimeOffset startedAt)
    {
        var saga = StoredSaga(StoredPayment(key)).Handle(new SagaInput.Start(startedAt), Policy).Saga;
        _sagas.Update(saga);
        return saga;
    }

    // ---- payments ------------------------------------------------------------------------------------------

    [Fact]
    public void APaymentRoundTripsAndItsKeyIsUnique()
    {
        var payment = StoredPayment("key-1");

        _payments.FindById(payment.Id).Should().Be(payment);
        _payments.FindByIdempotencyKey("key-1").Should().Be(payment);
        _payments.FindByIdempotencyKey("other").Should().BeNull();
        var duplicate = () => _payments.Insert(new Payment(PaymentId.NewId(), payment.LoanId, EurAmount("1"),
            new DateOnly(2030, 1, 15), "key-1", "x", Now));
        duplicate.Should().Throw<DuplicateIdempotencyKey>();
    }

    // ---- sagas ---------------------------------------------------------------------------------------------

    [Fact]
    public void ASagaRoundTripsInEveryStateWithItsAmounts()
    {
        var payment = StoredPayment("key-1");
        var saga = StoredSaga(payment);
        _sagas.FindById(saga.Id).Should().Be(saga);
        _sagas.FindByPaymentId(payment.Id).Should().Be(saga);

        var awaiting = saga.Handle(new SagaInput.Start(Now), Policy).Saga;
        _sagas.Update(awaiting);
        var stored = _sagas.FindById(saga.Id)!;
        stored.State.Should().Be(new SagaState.AwaitingLoan());
        stored.Version.Should().Be(1);
        stored.Deadline.Should().Be(Now + Policy.Timeout);

        var refunding = stored.Handle(
            new SagaInput.LoanApplied(saga.CommandId, EurAmount("100.50"), EurAmount("50")), Policy).Saga;
        _sagas.Update(refunding);
        var withExcess = _sagas.FindById(saga.Id)!;
        withExcess.State.Should().Be(new SagaState.RefundPending(RefundCause.EXCESS));
        withExcess.Applied.Should().Be(EurAmount("100.5"));
        withExcess.Excess.Should().Be(EurAmount("50"));
        withExcess.Deadline.Should().BeNull();
        withExcess.Version.Should().Be(2);
    }

    [Fact]
    public void ARejectionAndAFailureAreStoredWithTheirReasons()
    {
        var rejectedPayment = StoredPayment("key-1");
        var rejected = StoredSaga(rejectedPayment).Handle(new SagaInput.Start(Now), Policy).Saga;
        var refused = rejected.Handle(new SagaInput.LoanRejected(rejected.CommandId, RejectionReason.NOT_FOUND),
            Policy).Saga;
        _sagas.Update(rejected);
        _sagas.Update(refused.WithVersion(1));
        var storedRefused = _sagas.FindById(refused.Id)!;
        storedRefused.State.Should().Be(new SagaState.RefundPending(RefundCause.REJECTED));
        storedRefused.Rejection.Should().Be(RejectionReason.NOT_FOUND);

        var failedPayment = StoredPayment("key-2");
        var saga = StoredSaga(failedPayment).Handle(new SagaInput.Start(Now), Policy).Saga;
        _sagas.Update(saga);
        var now = Now;
        saga = saga.WithVersion(1);
        for (var i = 0; i <= Policy.MaxResends; i++)
        {
            now += Policy.Timeout;
            saga = saga.Handle(new SagaInput.TimerFired(now), Policy).Saga;
            _sagas.Update(saga);
            saga = saga.WithVersion(saga.Version + 1);
        }

        var stored = _sagas.FindById(saga.Id)!;
        stored.State.Should().Be(new SagaState.Failed());
        stored.Failure.Should().Contain("3 resend");
        stored.Attempts.Should().Be(3);
    }

    [Fact]
    public void AStaleSagaUpdateIsRefused()
    {
        var saga = StoredSaga(StoredPayment("key-1"));
        var started = saga.Handle(new SagaInput.Start(Now), Policy).Saga;
        _sagas.Update(started);

        var stale = () => _sagas.Update(started);

        stale.Should().Throw<SagaConcurrentModification>();
        _sagas.FindById(saga.Id)!.Version.Should().Be(1);
    }

    [Fact]
    public void OnlyOverdueSagasThatAreWaitingAreDue()
    {
        var overdue = StartedSaga("key-1", Now);
        var notYet = StartedSaga("key-2", Now + TimeSpan.FromMinutes(10));
        StoredSaga(StoredPayment("key-3"));

        _sagas.FindDue(Now + Policy.Timeout, 10).Should().Equal(overdue.Id);
        _sagas.FindDue(Now + TimeSpan.FromHours(1), 10).Should().Equal(overdue.Id, notYet.Id);
        _sagas.FindDue(Now + TimeSpan.FromHours(1), 1).Should().HaveCount(1);
    }

    // ---- refunds -------------------------------------------------------------------------------------------

    [Fact]
    public void ARefundIsCreatedOnceAndIssuedOnce()
    {
        var payment = StoredPayment("key-1");
        var saga = StoredSaga(payment);
        var refund = Refund.Pending(payment.Id, saga.Id, EurAmount("50"), RefundCause.EXCESS, Now);

        _refunds.InsertIfAbsent(refund);
        _refunds.InsertIfAbsent(refund);

        _pg.Count("refunds").Should().Be(1);
        _refunds.FindPending(10).Should().Equal(refund);
        _refunds.FindForPayment(payment.Id).Should().Equal(refund);

        _refunds.RecordFailure(refund.Id, "gateway timeout");
        var failed = _refunds.FindPending(10).Should().ContainSingle().Subject;
        failed.Attempts.Should().Be(1);
        failed.LastError.Should().Be("gateway timeout");

        _refunds.MarkIssued(refund.Id, Now).Should().BeTrue();
        _refunds.MarkIssued(refund.Id, Now).Should().BeFalse("the second worker loses");
        _refunds.FindPending(10).Should().BeEmpty();
        var issued = _refunds.FindForPayment(payment.Id).Should().ContainSingle().Subject;
        issued.Status.Should().Be(RefundStatus.ISSUED);
        issued.IssuedAt.Should().Be(Now);
        issued.LastError.Should().BeNull();
    }

    // ---- loan view -----------------------------------------------------------------------------------------

    [Fact]
    public void TheLoanViewKeepsTheCurrencyAndIgnoresOlderEvents()
    {
        var loan = new LoanId(Guid.NewGuid());

        _views.Upsert(loan, "EUR", "DRAFT", Now);
        _views.Upsert(loan, null, "ACTIVE", Now.AddSeconds(1));
        var view = _views.Find(loan)!;
        view.Currency.Should().Be("EUR");
        view.State.Should().Be("ACTIVE");

        _views.Upsert(loan, null, "DRAFT", Now.AddSeconds(-5));
        _views.Find(loan)!.State.Should().Be("ACTIVE");
        _views.Find(new LoanId(Guid.NewGuid())).Should().BeNull();
    }

    // ---- inbox ---------------------------------------------------------------------------------------------

    [Fact]
    public void TheInboxDeduplicatesAndRollsBackWithTheWork()
    {
        var id = Guid.NewGuid();
        _inbox.FirstDelivery(id).Should().BeTrue();
        _inbox.FirstDelivery(id).Should().BeFalse();

        var rolledBack = Guid.NewGuid();
        var failing = () => _pg.Tx.Execute(() =>
        {
            _inbox.FirstDelivery(rolledBack).Should().BeTrue();
            throw new InvalidOperationException("boom");
        });
        failing.Should().Throw<InvalidOperationException>();
        _inbox.FirstDelivery(rolledBack).Should().BeTrue();
    }

    // ---- outbox --------------------------------------------------------------------------------------------

    [Fact]
    public void TheWriterKeepsMessagesOfOneTransactionInOrderAndTheRelayHandsThemOverOldestFirst()
    {
        var writer = new OutboxWriter(_outbox, _clock, new StubEnvelopes());
        var payment = StoredPayment("key-1");
        var saga = PaymentAllocationSaga.Begin(payment.Id, payment.LoanId, payment.Amount);
        ISagaMessages.ApplyPaymentToLoan Command() => new(saga.Id, saga.CommandId, payment.Id, payment.LoanId,
            payment.Amount, payment.ReceivedOn);

        _pg.Tx.Execute(() =>
        {
            writer.SendApplyPayment(Command());
            writer.Publish(new PaymentCompleted(payment.Id, payment.LoanId, EurAmount("1"), EurAmount("1"),
                EurAmount("0"), new DateOnly(2030, 1, 15)));
            writer.SendApplyPayment(Command());
        });

        var seen = new List<PostgresOutbox.OutboxRow>();
        _outbox.RelayBatch(10, seen.Add).Should().Be(3);

        seen.Select(row => row.Topic).Should().Equal("loan.commands.v1", "payment.events.v1", "loan.commands.v1");
        seen[0].MessageKey.Should().Be(payment.LoanId.ToString());
        seen[0].Envelope.Should().Contain(saga.CommandId.ToString());
        seen[2].Envelope.Should().Be(seen[0].Envelope, "a resend carries the same envelope id");
        _outbox.RelayBatch(10, seen.Add).Should().Be(0, "published rows are not relayed again");
        _pg.Db.Query("SELECT count(*) FROM outbox WHERE published_at IS NOT NULL", r => r.GetInt64(0)).Single()
            .Should().Be(3);
    }

    [Fact]
    public void AFailingHandlerStopsTheBatchAndCountsTheAttempt()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _pg.Tx.Execute(() =>
        {
            _outbox.Append(first, "t", "k", "type", "{}", "{}", Now);
            _outbox.Append(second, "t", "k", "type", "{}", "{}", Now.AddSeconds(1));
        });

        var published = _outbox.RelayBatch(10, _ => throw new InvalidOperationException("broker down"));

        published.Should().Be(0);
        Attempts(first).Should().Be(1);
        Attempts(second).Should().Be(0);
        _outbox.RelayBatch(10, _ => { }).Should().Be(2);
        _outbox.DeletePublishedBefore(Now + TimeSpan.FromDays(3650)).Should().Be(2);
    }

    private int Attempts(Guid id) =>
        _pg.Db.Query("SELECT attempts FROM outbox WHERE id = @id", r => r.GetInt32(0), ("id", id)).Single();

    private sealed class StubEnvelopes : IEnvelopeBuilder
    {
        public IEnvelopeBuilder.Built ApplyPaymentToLoan(ISagaMessages.ApplyPaymentToLoan command, DateTimeOffset now) =>
            new("loan.commands.v1", command.LoanId.ToString(), "payment.ApplyPaymentToLoan.v1",
                $"{{\"id\":\"{command.CommandId}\"}}", "{}");

        public IEnvelopeBuilder.Built Event(PaymentEvent paymentEvent, Guid messageId, DateTimeOffset now) =>
            new("payment.events.v1", paymentEvent.LoanId.ToString(), "payment.PaymentCompleted.v1",
                $"{{\"id\":\"{messageId}\"}}", "{}");
    }
}

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
