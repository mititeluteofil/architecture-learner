using System.Globalization;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanApplication.Service;
using LoanServicing.LoanApplication.Tests.Testing;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanApplication.Tests.Service;

/// <summary>Wires every service by hand against the in-memory adapters.</summary>
public abstract class UseCaseTestBase
{
    protected static readonly Currency EUR = Currency.GetInstance("EUR");
    protected static readonly Currency USD = Currency.GetInstance("USD");
    protected static readonly DateOnly START = new(2025, 1, 10);

    protected readonly InMemoryLoanRepository Repository = new();
    protected readonly RecordingEventPublisher Publisher = new();
    protected readonly FixedClock Clock = new(START);
    protected readonly Dictionary<Currency, decimal> UsdRates = [];
    protected readonly IExchangeRates Rates;

    protected UseCaseTestBase()
    {
        Rates = new TestRates(this);
    }

    protected IOriginateLoan Originate() => new OriginateLoanService(Repository, Publisher);

    protected IActivateLoan Activate() => new ActivateLoanService(Repository, Publisher, Clock);

    protected IApplyPayment ApplyPayment() => new ApplyPaymentService(Repository, Publisher, Rates, Clock);

    protected IEvaluateDelinquency Evaluate() => new EvaluateDelinquencyService(Repository, Publisher, Clock, DelinquencyPolicy.Standard());

    protected ICloseLoan Close() => new CloseLoanService(Repository, Publisher, Clock);

    protected IGetLoan Get() => new GetLoanService(Repository);

    protected static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    protected static Money Usd(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), USD);

    protected LoanId Originated()
    {
        Loan loan = Originate().Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), Eur("1000.00"), InterestRate.OfPercent("12"), new Term(3), START));
        return loan.Id;
    }

    protected LoanId Activated()
    {
        LoanId id = Originated();
        Activate().Execute(new IActivateLoan.Command(id));
        return id;
    }

    protected static IApplyPayment.Command Payment(LoanId id, Money amount) => new(id, PaymentId.NewId(), amount);

    /// <summary>Rates into EUR only, taken from <see cref="UsdRates"/>.</summary>
    private sealed class TestRates : IExchangeRates
    {
        private readonly UseCaseTestBase _owner;

        internal TestRates(UseCaseTestBase owner)
        {
            _owner = owner;
        }

        public decimal? Rate(Currency from, Currency to) =>
            to.Equals(EUR) && _owner.UsdRates.TryGetValue(from, out decimal rate) ? rate : null;
    }
}
