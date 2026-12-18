using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanApplication.Service;
using LoanServicing.LoanApplication.Tests.Testing;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Tests.Service;

public class LoanUseCasesTests : UseCaseTestBase
{
    [Fact]
    public void originate_saves_draft_and_publishes_event()
    {
        Loan loan = Originate().Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), Eur("500"), InterestRate.OfPercent("5"), new Term(6), START));
        Repository.FindById(loan.Id)!.State.Should().Be(new Draft());
        loan.Schedule.Installments.Should().HaveCount(6);
        Publisher.Published.Should().ContainSingle().Which.Should().BeOfType<LoanOriginated>();
    }

    [Fact]
    public void activate_uses_the_clock_date()
    {
        LoanId id = Originated();
        Activate().Execute(new IActivateLoan.Command(id));
        Get().Execute(new IGetLoan.Command(id)).State.Should().Be(new Active(START));
        Publisher.Published.Select(e => e.GetType()).Should().Equal(typeof(LoanOriginated), typeof(LoanActivated));
    }

    [Fact]
    public void activate_twice_is_illegal_and_publishes_nothing_more()
    {
        LoanId id = Activated();
        int before = Publisher.Published.Count;
        Action act = () => Activate().Execute(new IActivateLoan.Command(id));
        act.Should().Throw<IllegalTransition>();
        Publisher.Published.Should().HaveCount(before);
    }

    [Fact]
    public void apply_payment_saves_and_publishes_in_order()
    {
        LoanId id = Activated();
        PaymentApplication result = ApplyPayment().Execute(Payment(id, Eur("400.00")));
        result.Applied.Should().Be(Eur("400.00"));
        Get().Execute(new IGetLoan.Command(id)).Outstanding.Should().Be(Eur("616.70"));
        Publisher.Published.Select(e => e.GetType()).Should().Equal(typeof(LoanOriginated), typeof(LoanActivated), typeof(PaymentApplied));
    }

    [Fact]
    public void full_payment_returns_excess_and_publishes_paid_in_full()
    {
        LoanId id = Activated();
        Loan loan = Get().Execute(new IGetLoan.Command(id));
        Money amount = loan.Schedule.TotalOutstanding().Plus(Eur("3.00"));
        PaymentApplication result = ApplyPayment().Execute(Payment(id, amount));
        result.Excess.Should().Be(Eur("3.00"));
        Get().Execute(new IGetLoan.Command(id)).State.Should().Be(new PaidInFull(START));
        Publisher.Published[^1].Should().BeOfType<LoanPaidInFull>();
    }

    [Fact]
    public void foreign_currency_payment_is_converted_and_retried()
    {
        LoanId id = Activated();
        UsdRates[USD] = 0.9255m;
        PaymentApplication result = ApplyPayment().Execute(Payment(id, Usd("10.00")));
        result.Applied.Should().Be(Eur("9.26"));
        Get().Execute(new IGetLoan.Command(id)).Schedule.TotalOutstanding().Should().Be(Eur("1020.07").Minus(Eur("9.26")));
    }

    [Fact]
    public void foreign_currency_without_rate_rethrows_and_saves_nothing()
    {
        LoanId id = Activated();
        int before = Publisher.Published.Count;
        Action act = () => ApplyPayment().Execute(Payment(id, Usd("10.00")));
        act.Should().Throw<CurrencyMismatch>();
        Publisher.Published.Should().HaveCount(before);
        Get().Execute(new IGetLoan.Command(id)).Outstanding.Should().Be(Eur("1000.00"));
    }

    [Fact]
    public void evaluate_delinquency_marks_and_cures()
    {
        LoanId id = Activated();
        Clock.SetToday(START.AddDays(30));
        Loan loan = Evaluate().Execute(new IEvaluateDelinquency.Command(id));
        loan.State.Should().Be(new Delinquent(START.AddDays(30), 30));
        ApplyPayment().Execute(Payment(id, Eur("340.02")));
        loan = Evaluate().Execute(new IEvaluateDelinquency.Command(id));
        loan.State.Should().Be(new Active(START.AddDays(30)));
        Publisher.Published.Select(e => e.GetType()).Should().Equal(
            typeof(LoanOriginated), typeof(LoanActivated), typeof(LoanDelinquent), typeof(PaymentApplied), typeof(LoanCured));
    }

    [Fact]
    public void evaluate_delinquency_before_threshold_changes_nothing()
    {
        LoanId id = Activated();
        Clock.SetToday(START.AddDays(29));
        Loan loan = Evaluate().Execute(new IEvaluateDelinquency.Command(id));
        loan.State.Should().Be(new Active(START));
        Publisher.Published.Should().HaveCount(2);
    }

    [Fact]
    public void close_requires_paid_in_full()
    {
        LoanId id = Activated();
        Action early = () => Close().Execute(new ICloseLoan.Command(id));
        early.Should().Throw<IllegalTransition>();
        Loan loan = Get().Execute(new IGetLoan.Command(id));
        ApplyPayment().Execute(Payment(id, loan.Schedule.TotalOutstanding()));
        Loan closed = Close().Execute(new ICloseLoan.Command(id));
        closed.State.Should().Be(new Closed(START));
        Publisher.Published[^1].Should().BeOfType<LoanClosed>();
    }

    [Fact]
    public void unknown_loan_is_not_found_for_every_use_case()
    {
        LoanId id = LoanId.NewId();
        Action get = () => Get().Execute(new IGetLoan.Command(id));
        Action activate = () => Activate().Execute(new IActivateLoan.Command(id));
        Action pay = () => ApplyPayment().Execute(Payment(id, Eur("1")));
        Action evaluate = () => Evaluate().Execute(new IEvaluateDelinquency.Command(id));
        Action close = () => Close().Execute(new ICloseLoan.Command(id));
        get.Should().Throw<LoanNotFound>().WithMessage("Loan " + id + " not found");
        activate.Should().Throw<LoanNotFound>();
        pay.Should().Throw<LoanNotFound>();
        evaluate.Should().Throw<LoanNotFound>();
        close.Should().Throw<LoanNotFound>();
        Publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void nothing_is_published_when_save_fails()
    {
        LoanId id = Activated();
        int before = Publisher.Published.Count;
        var failing = new FailingSaveRepository(Repository);
        Action pay = () => new ApplyPaymentService(failing, Publisher, Rates, Clock).Execute(Payment(id, Eur("10")));
        Action originate = () => new OriginateLoanService(failing, Publisher).Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), Eur("5"), InterestRate.OfPercent("1"), new Term(1), START));
        pay.Should().Throw<InvalidOperationException>();
        originate.Should().Throw<InvalidOperationException>();
        Publisher.Published.Should().HaveCount(before);
    }

    [Fact]
    public void save_happens_before_publish()
    {
        var repo = new InMemoryLoanRepository();
        var checking = new CheckingPublisher(repo);
        new OriginateLoanService(repo, checking).Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), Eur("5"), InterestRate.OfPercent("1"), new Term(1), START));
        checking.SizeAtPublish.Should().Be(1, "saved before publishing");
    }

    [Fact]
    public void in_memory_repository_stores_copies()
    {
        LoanId id = Originated();
        Loan loaded = Repository.FindById(id)!;
        loaded.Activate(START); // never saved
        Repository.FindById(id)!.State.Should().Be(new Draft());
    }

    private sealed class FailingSaveRepository : ILoanRepository
    {
        private readonly InMemoryLoanRepository _inner;

        internal FailingSaveRepository(InMemoryLoanRepository inner)
        {
            _inner = inner;
        }

        public Loan? FindById(LoanId id) => _inner.FindById(id);

        public void Save(Loan loan) => throw new InvalidOperationException("db down");
    }

    private sealed class CheckingPublisher : ILoanEventPublisher
    {
        private readonly InMemoryLoanRepository _repository;

        internal CheckingPublisher(InMemoryLoanRepository repository)
        {
            _repository = repository;
        }

        public int SizeAtPublish { get; private set; } = -1;

        public void Publish(IReadOnlyList<LoanEvent> events) => SizeAtPublish = _repository.Size;
    }
}
