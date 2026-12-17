using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanDelinquencyTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly Due = new(2025, 2, 10);
    private static readonly DelinquencyPolicy Policy = DelinquencyPolicy.Standard();

    private static Money Eur(string a) => new(decimal.Parse(a, CultureInfo.InvariantCulture), EurCcy);

    /// <summary>100.00 at 0% over 4 months: installments of 25.00 due on the 10th from 2025-02-10.</summary>
    private static Loan Active()
    {
        var loan = Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100.00"), new InterestRate(0m), new Term(4), Due);
        loan.Activate(D1);
        loan.PullEvents();
        return loan;
    }

    [Fact]
    public void twenty_nine_days()
    {
        var loan = Active();
        loan.EvaluateDelinquency(Due.AddDays(29), Policy);
        loan.State.Should().Be(new Active(D1));
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void thirty_days()
    {
        var loan = Active();
        loan.EvaluateDelinquency(Due.AddDays(30), Policy);
        loan.State.Should().Be(new Delinquent(Due.AddDays(30), 30));
        loan.PullEvents().Should().Equal(new LoanDelinquent(loan.Id, 30, Due.AddDays(30)));
    }

    [Fact]
    public void before_first_due_date()
    {
        var loan = Active();
        loan.EvaluateDelinquency(Due.AddDays(-1), Policy);
        loan.State.Should().Be(new Active(D1));
    }

    [Fact]
    public void cure()
    {
        var loan = Active();
        var today = Due.AddDays(30);
        loan.EvaluateDelinquency(today, Policy);
        loan.PullEvents();
        loan.ApplyPayment(new PaymentId(Guid.NewGuid()), Eur("25.00"), today);
        loan.State.Should().BeOfType<Delinquent>(); // a payment alone does not cure
        loan.PullEvents();
        loan.EvaluateDelinquency(today, Policy);
        loan.State.Should().Be(new Active(today));
        loan.PullEvents().Should().Equal(new LoanCured(loan.Id, today));
    }

    [Fact]
    public void re_evaluation()
    {
        var loan = Active();
        var first = Due.AddDays(30);
        loan.EvaluateDelinquency(first, Policy);
        loan.PullEvents();
        loan.EvaluateDelinquency(first.AddDays(10), Policy);
        loan.State.Should().Be(new Delinquent(first, 40));
        loan.PullEvents().Should().BeEmpty();
    }
}
