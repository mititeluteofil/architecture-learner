using System.Globalization;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Service;
using LoanServicing.Loans.Application.Tests.Fixture;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;
using LoanServicing.Loans.Domain.Service;

namespace LoanServicing.Loans.Application.Tests.Service;

/// <summary>Use cases against in-memory adapters.</summary>
public class UseCaseTest
{
    private static readonly Currency Euro = Currency.GetInstance("EUR");
    private static readonly Currency Usd = Currency.GetInstance("USD");
    private static readonly DateOnly Start = new(2025, 1, 1);
    private static readonly DateOnly FirstDue = new(2025, 2, 1);

    private readonly RecordingLoanEventPublisher _publisher = new();
    private readonly FixedClock _clock = new(Start);
    private readonly StubExchangeRates _rates = new(0.5m);
    private readonly IOriginateLoan _originate;
    private readonly IActivateLoan _activate;
    private readonly IApplyPayment _applyPayment;
    private readonly IEvaluateDelinquency _evaluate;
    private readonly ICloseLoan _close;
    private readonly IGetLoan _get;

    public UseCaseTest()
    {
        var repository = new InMemoryLoanRepository();
        _originate = new OriginateLoanService(repository, _publisher);
        _activate = new ActivateLoanService(repository, _publisher, _clock);
        _applyPayment = new ApplyPaymentService(repository, _publisher, _rates, _clock);
        _evaluate = new EvaluateDelinquencyService(repository, _publisher, _clock, DelinquencyPolicy.Standard);
        _close = new CloseLoanService(repository, _publisher, _clock);
        _get = new GetLoanService(repository);
    }

    private static Money Eur(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Euro);

    private LoanId Originated() => _originate.Originate(new IOriginateLoan.Command(
        new BorrowerId(Guid.NewGuid()), Eur("1200"), new InterestRate(0m), new Term(12), FirstDue));

    private LoanId Active()
    {
        var id = Originated();
        _activate.Activate(new IActivateLoan.Command(id));
        return id;
    }

    private PaymentApplication Pay(LoanId id, Money amount) =>
        _applyPayment.Apply(new IApplyPayment.Command(id, new PaymentId(Guid.NewGuid()), amount));

    private Loan Get(LoanId id) => _get.Get(new IGetLoan.Query(id));

    [Fact(DisplayName = "originate saves a draft loan with its schedule and publishes LoanOriginated")]
    public void Originate_saves_and_publishes()
    {
        var id = Originated();
        var loan = Get(id);
        loan.Schedule.Installments.Should().HaveCount(12);
        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<LoanOriginated>();
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact(DisplayName = "activate dates the loan from the clock and publishes LoanActivated")]
    public void Activate_uses_clock()
    {
        var id = Originated();
        _activate.Activate(new IActivateLoan.Command(id));
        Get(id).State.Should().Be(new LoanState.Active(Start));
        _publisher.Published[^1].Should().BeOfType<LoanActivated>();
    }

    [Fact(DisplayName = "apply payment allocates, saves and publishes PaymentApplied")]
    public void Apply_payment()
    {
        var id = Active();
        var result = Pay(id, Eur("250"));
        result.Applied.Should().Be(Eur("250"));
        result.Excess.Should().Be(Money.Zero(Euro));
        Get(id).OutstandingBalance.Should().Be(Eur("950"));
        _publisher.Published[^1].Should().BeOfType<PaymentApplied>();
    }

    [Fact(DisplayName = "paying everything with extra returns the excess and publishes LoanPaidInFull")]
    public void Pay_in_full_with_excess()
    {
        var id = Active();
        var result = Pay(id, Eur("1300"));
        result.Excess.Should().Be(Eur("100"));
        Get(id).State.Should().Be(new LoanState.PaidInFull(Start));
        _publisher.Published[^1].Should().BeOfType<LoanPaidInFull>();
    }

    [Fact(DisplayName = "a payment in another currency is converted at the fetched rate and retried once")]
    public void Currency_mismatch_converts_and_retries()
    {
        var id = Active();
        var result = Pay(id, new Money(200m, Usd));
        _rates.Calls.Should().Be(1);
        result.Applied.Should().Be(Eur("100"));
        Get(id).OutstandingBalance.Should().Be(Eur("1100"));
    }

    [Fact(DisplayName = "a payment in the loan currency does not fetch a rate")]
    public void Same_currency_no_rate()
    {
        Pay(Active(), Eur("10"));
        _rates.Calls.Should().Be(0);
    }

    [Fact(DisplayName = "evaluate delinquency marks a loan 30 days past due delinquent, and cures it once paid up")]
    public void Delinquency_and_cure()
    {
        var id = Active();
        _clock.SetDay(FirstDue.AddDays(29));
        _evaluate.Evaluate(new IEvaluateDelinquency.Command(id));
        Get(id).State.Should().Be(new LoanState.Active(Start));

        _clock.SetDay(FirstDue.AddDays(30));
        _evaluate.Evaluate(new IEvaluateDelinquency.Command(id));
        Get(id).State.Should().Be(new LoanState.Delinquent(FirstDue.AddDays(30), 30));
        _publisher.Published[^1].Should().BeOfType<LoanDelinquent>();

        Pay(id, Eur("100"));
        _evaluate.Evaluate(new IEvaluateDelinquency.Command(id));
        Get(id).State.Should().Be(new LoanState.Active(FirstDue.AddDays(30)));
        _publisher.Published[^1].Should().BeOfType<LoanCured>();
    }

    [Fact(DisplayName = "close works once the loan is paid in full and publishes LoanClosed")]
    public void Close_after_paid()
    {
        var id = Active();
        Pay(id, Eur("1200"));
        _close.Close(new ICloseLoan.Command(id));
        Get(id).State.Should().Be(new LoanState.Closed(Start));
        _publisher.Published[^1].Should().BeOfType<LoanClosed>();
    }

    [Fact(DisplayName = "domain refusals propagate and nothing is published")]
    public void Refusal_publishes_nothing()
    {
        var id = Active();
        var before = _publisher.Published.Count;
        var act = () => _close.Close(new ICloseLoan.Command(id));
        act.Should().Throw<IllegalTransition>();
        _publisher.Published.Should().HaveCount(before);
    }

    [Fact(DisplayName = "an unknown loan is reported as LoanNotFound by every use case")]
    public void Unknown_loan()
    {
        var id = LoanId.NewId();
        var get = () => Get(id);
        var activate = () => _activate.Activate(new IActivateLoan.Command(id));
        var pay = () => Pay(id, Eur("1"));
        var evaluate = () => _evaluate.Evaluate(new IEvaluateDelinquency.Command(id));
        var close = () => _close.Close(new ICloseLoan.Command(id));
        get.Should().Throw<LoanNotFound>();
        activate.Should().Throw<LoanNotFound>();
        pay.Should().Throw<LoanNotFound>();
        evaluate.Should().Throw<LoanNotFound>();
        close.Should().Throw<LoanNotFound>();
    }
}
