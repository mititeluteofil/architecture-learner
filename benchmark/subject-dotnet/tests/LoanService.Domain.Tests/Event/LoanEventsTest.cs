using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Event;

public class LoanEventsTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly Due = new(2025, 2, 10);
    private static readonly BorrowerId Borrower = new(Guid.NewGuid());
    private static readonly InterestRate Rate = new(0m);

    private static Money Eur(string a) => new(decimal.Parse(a, CultureInfo.InvariantCulture), EurCcy);

    private static PaymentId Pid() => new(Guid.NewGuid());

    private static Loan Originate() => Loan.Originate(LoanId.NewId(), Borrower, Eur("100.00"), Rate, new Term(4), Due);

    [Fact]
    public void originated()
    {
        var loan = Originate();
        loan.PullEvents().Should().Equal(new LoanOriginated(loan.Id, Borrower, Eur("100.00"), Rate, new Term(4)));
    }

    [Fact]
    public void pull_clears()
    {
        var loan = Originate();
        loan.PullEvents().Should().HaveCount(1);
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void pulled_list_is_a_snapshot()
    {
        var loan = Originate();
        var pulled = loan.PullEvents();
        loan.Activate(D1);
        pulled.Should().HaveCount(1);
        var act = () => ((ICollection<LoanEvent>)pulled).Add(new LoanActivated(loan.Id, D1));
        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void lifecycle_order()
    {
        var loan = Originate();
        loan.Activate(D1);
        loan.ApplyPayment(Pid(), Eur("40.00"), Due);
        var late = Due.AddDays(60);
        loan.EvaluateDelinquency(late, DelinquencyPolicy.Standard());
        var last = loan.ApplyPayment(Pid(), Eur("60.00"), late);
        loan.Close(late);
        last.Excess.IsZero.Should().BeTrue();
        loan.PullEvents().Select(e => e.GetType().Name).Should().Equal(
            "LoanOriginated", "LoanActivated", "PaymentApplied", "LoanDelinquent",
            "PaymentApplied", "LoanPaidInFull", "LoanClosed");
    }

    [Fact]
    public void payment_event()
    {
        var loan = Originate();
        loan.Activate(D1);
        loan.PullEvents();
        var id = Pid();
        loan.ApplyPayment(id, Eur("100.50"), Due);
        loan.PullEvents().Should().Equal(
            new PaymentApplied(loan.Id, id, Eur("100.00"), Eur("0.50"), Due),
            new LoanPaidInFull(loan.Id, Due));
    }

    [Fact]
    public void cured()
    {
        var loan = Originate();
        loan.Activate(D1);
        loan.EvaluateDelinquency(Due.AddDays(30), DelinquencyPolicy.Standard());
        loan.PullEvents();
        loan.EvaluateDelinquency(Due.AddDays(30), new DelinquencyPolicy(1000));
        loan.PullEvents().Should().Equal(new LoanCured(loan.Id, Due.AddDays(30)));
    }

    [Fact]
    public void rejected_records_nothing()
    {
        var loan = Originate();
        loan.PullEvents();
        var act = () => loan.Close(D1);
        act.Should().Throw<Exception>();
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void version()
    {
        Originate().Version.Should().Be(0);
    }
}
