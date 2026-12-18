using FluentAssertions;
using LoanServicing.PaymentsApplication.Error;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Npgsql;
using static LoanServicing.PaymentsApplication.Port.Out.ILoanViews;
using Saga = LoanServicing.PaymentsDomain.Model.Saga;

namespace LoanServicing.PaymentsAdapterPersistence.Tests;

/// <summary>The SQL adapters against a real Postgres 16 migrated with the real files (ADR-0018).</summary>
public class PaymentsPersistenceTests
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2030-01-10T10:00:00Z", global::System.Globalization.CultureInfo.InvariantCulture);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly JdbcClient _jdbc = PostgresSupport.Jdbc();
    private readonly TimeProvider _clock = new FixedClock(Now);
    private readonly JdbcPaymentRepository _payments;
    private readonly JdbcSagaRepository _sagas;
    private readonly JdbcRefundRepository _refunds;

    public PaymentsPersistenceTests()
    {
        _payments = new JdbcPaymentRepository(_jdbc, _clock);
        _sagas = new JdbcSagaRepository(_jdbc);
        _refunds = new JdbcRefundRepository(_jdbc, _clock);
        foreach (string table in new[] { "refunds", "payment_sagas", "payments", "loan_view", "inbox" })
        {
            _jdbc.Update("DELETE FROM " + table);
        }
    }

    private static Money EurOf(string amount) => new(decimal.Parse(amount, global::System.Globalization.CultureInfo.InvariantCulture), Eur);

    private Payment NewPayment()
    {
        Payment payment = Payment.Receive(PaymentId.NewId(), new LoanId(Guid.NewGuid()), EurOf("100.00"), new DateOnly(2030, 1, 10));
        _payments.Save(payment);
        return payment;
    }

    private Saga Insert(SagaState state, DateTimeOffset? deadline)
    {
        var saga = new Saga(SagaId.NewId(), NewPayment().Id, state, deadline, 0);
        _sagas.Insert(saga);
        return saga;
    }

    // ---- payments ----

    [Fact]
    public void a_payment_round_trips_and_keeps_what_the_loan_replied()
    {
        Payment payment = NewPayment();
        _payments.FindById(payment.Id).Should().Be(payment);

        Payment applied = payment.WithApplication(EurOf("80.00"), EurOf("20.00"));
        _payments.Save(applied);
        _payments.FindById(payment.Id).Should().Be(applied);

        Payment rejected = payment.WithRejection(RejectionReason.NOT_FOUND);
        _payments.Save(rejected);
        _payments.FindById(payment.Id).Should().Be(rejected);
        _payments.FindById(PaymentId.NewId()).Should().BeNull();
    }

    // ---- sagas ----

    [Fact]
    public void a_saga_round_trips_through_exactly_the_columns_of_adr_0023()
    {
        Payment payment = NewPayment();
        var saga = new Saga(SagaId.NewId(), payment.Id, new SagaState.AwaitingLoan(2), Now.AddSeconds(300), 0);
        _sagas.Insert(saga);

        _sagas.FindByPaymentId(payment.Id).Should().Be(saga);
        _sagas.LockById(saga.Id).Should().Be(saga);
        List<string> columns = _jdbc.Query(
            "SELECT column_name FROM information_schema.columns WHERE table_name = 'payment_sagas' ORDER BY ordinal_position",
            null,
            rs => rs.GetString(0));
        columns.Should().Equal("id", "payment_id", "state", "step", "attempts", "deadline", "version");
        _jdbc.Single("SELECT state || '/' || step || '/' || attempts FROM payment_sagas", null, rs => rs.GetString(0))
            .Should().Be("AWAITING_LOAN/APPLY_TO_LOAN/2");
    }

    [Fact]
    public void an_update_bumps_the_version_and_a_stale_update_is_a_concurrent_modification()
    {
        Payment payment = NewPayment();
        var saga = Saga.Start(SagaId.NewId(), payment.Id);
        _sagas.Insert(saga);

        _sagas.Update(saga.MoveTo(new SagaState.AwaitingLoan(0), Now.AddSeconds(300)));

        Saga stored = _sagas.LockById(saga.Id)!;
        stored.Version.Should().Be(1);
        stored.State.Should().Be(new SagaState.AwaitingLoan(0));
        FluentActions.Invoking(() => _sagas.Update(saga.MoveTo(new SagaState.Completed(), null)))
            .Should().Throw<ConcurrentModification>();
        _sagas.LockById(saga.Id)!.State.Should().Be(new SagaState.AwaitingLoan(0));
    }

    [Fact]
    public void the_transient_applied_state_is_never_stored()
    {
        Payment payment = NewPayment();
        var saga = Saga.Start(SagaId.NewId(), payment.Id);

        FluentActions.Invoking(() => _sagas.Insert(saga.MoveTo(new SagaState.Applied(EurOf("1.00"), EurOf("0.00")), null)))
            .Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void the_sweeper_finds_only_due_sagas_in_the_right_state()
    {
        Saga overdue = Insert(new SagaState.AwaitingLoan(0), Now.AddSeconds(-1));
        Insert(new SagaState.AwaitingLoan(0), Now.AddSeconds(60));
        Saga refundDue = Insert(new SagaState.RefundPending(RefundReason.EXCESS, 1), Now);
        Insert(new SagaState.Completed(), null);
        Insert(new SagaState.Failed(Step.APPLY_TO_LOAN), null);

        _sagas.FindDueAwaitingLoan(Now, 10).Should().Equal(overdue.Id);
        _sagas.FindDueRefunds(Now, 10).Should().Equal(refundDue.Id);
    }

    [Fact]
    public async Task two_transactions_on_one_saga_take_turns()
    {
        Saga saga = Insert(new SagaState.AwaitingLoan(0), Now);
        TransactionTemplate tx = PostgresSupport.Transaction();
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int order = 0;

        Task<int> first = Task.Run(() => tx.Execute(() =>
        {
            _sagas.LockById(saga.Id);
            holding.Set();
            release.Wait();
            return Interlocked.Increment(ref order);
        }));
        holding.Wait();
        Task<int> second = Task.Run(() => tx.Execute(() =>
        {
            _sagas.LockById(saga.Id);
            return Interlocked.Increment(ref order);
        }));
        await Task.Delay(300);
        second.IsCompleted.Should().BeFalse();
        release.Set();
        (await first).Should().Be(1);
        (await second).Should().Be(2);
    }

    // ---- refunds ----

    [Fact]
    public void a_refund_round_trips_and_one_payment_has_one_refund()
    {
        Payment payment = NewPayment();
        Refund refund = Refund.Request(payment.Id, EurOf("20.00"), RefundReason.EXCESS);
        _refunds.Save(refund);
        _refunds.FindByPayment(payment.Id).Should().Be(refund);

        _refunds.Save(refund.Failed(false));
        Refund stored = _refunds.FindByPayment(payment.Id)!;
        stored.Status.Should().Be(RefundStatus.PENDING);
        stored.Attempts.Should().Be(1);

        // the DuplicateKeyException counterpart: unique violation 23505
        FluentActions.Invoking(() => _refunds.Save(Refund.Request(payment.Id, EurOf("1.00"), RefundReason.EXCESS)))
            .Should().Throw<PostgresException>().Which.SqlState.Should().Be("23505");
    }

    // ---- inbox ----

    [Fact]
    public void the_inbox_answers_true_only_the_first_time()
    {
        var inbox = new JdbcInbox(_jdbc, _clock);
        Guid id = Guid.NewGuid();

        inbox.FirstTime(id).Should().BeTrue();
        inbox.FirstTime(id).Should().BeFalse();
        inbox.FirstTime(Guid.NewGuid()).Should().BeTrue();
    }

    [Fact]
    public void a_rolled_back_inbox_row_does_not_count_as_handled()
    {
        var inbox = new JdbcInbox(_jdbc, _clock);
        Guid id = Guid.NewGuid();

        FluentActions.Invoking(() => PostgresSupport.Transaction().Execute(() =>
        {
            inbox.FirstTime(id).Should().BeTrue();
            throw new RollbackRequested();
        })).Should().Throw<RollbackRequested>();

        inbox.FirstTime(id).Should().BeTrue();
    }

    private sealed class RollbackRequested : Exception;

    // ---- loan_view ----

    [Fact]
    public void loan_view_caches_currency_and_state_and_ignores_loans_it_never_saw_originated()
    {
        var views = new JdbcLoanViews(_jdbc, _clock);
        var loan = new LoanId(Guid.NewGuid());

        views.Upsert(loan, null, "ACTIVE").Should().BeFalse();
        views.Find(loan).Should().BeNull();
        views.Upsert(loan, Eur, "DRAFT").Should().BeTrue();
        views.Upsert(loan, null, "ACTIVE").Should().BeTrue();

        views.Find(loan).Should().Be(new LoanView(loan, Eur, "ACTIVE"));
    }
}
