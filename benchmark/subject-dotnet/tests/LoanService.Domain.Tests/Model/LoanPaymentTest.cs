using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanPaymentTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly Due = new(2025, 2, 10);

    private static Money Eur(string a) => new(decimal.Parse(a, CultureInfo.InvariantCulture), EurCcy);

    private static PaymentId Pid() => new(Guid.NewGuid());

    /// <summary>1200.00 at 12% over 12 months: installment 1 has 12.00 interest.</summary>
    private static Loan Active()
    {
        var loan = Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("1200.00"), new InterestRate(12m), new Term(12), Due);
        loan.Activate(D1);
        loan.PullEvents();
        return loan;
    }

    private static Money TotalDue(Installment i) => i.PrincipalDue.Plus(i.InterestDue);

    [Fact]
    public void interest_before_principal()
    {
        var loan = Active();
        var result = loan.ApplyPayment(Pid(), Eur("10.00"), Due);
        result.Lines.Should().Equal(new InstallmentAllocation(1, Eur("10.00"), Eur("0.00")));
        var first = loan.Schedule.Installments[0];
        first.InterestPaid.Should().Be(Eur("10.00"));
        first.PrincipalPaid.Should().Be(Eur("0.00"));
        loan.Outstanding.Should().Be(Eur("1200.00"));
    }

    [Fact]
    public void oldest_first()
    {
        var loan = Active();
        var first = loan.Schedule.Installments[0];
        var result = loan.ApplyPayment(Pid(), TotalDue(first).Plus(Eur("0.01")), Due);
        result.Lines.Should().Equal(
            new InstallmentAllocation(1, first.InterestDue, first.PrincipalDue),
            new InstallmentAllocation(2, Eur("0.01"), Eur("0.00")));
        loan.Schedule.OldestUnsettled()!.Number.Should().Be(2);
        result.Excess.Should().Be(Eur("0.00"));
    }

    [Fact]
    public void early_payment_pays_scheduled_interest()
    {
        var loan = Active();
        var first = loan.Schedule.Installments[0];
        var second = loan.Schedule.Installments[1];
        var amount = TotalDue(first).Plus(second.InterestDue);
        loan.ApplyPayment(Pid(), amount, D1);
        loan.Schedule.Installments[1].InterestPaid.Should().Be(second.InterestDue);
        loan.Schedule.Installments[1].PrincipalPaid.Should().Be(Eur("0.00"));
    }

    [Fact]
    public void excess()
    {
        var loan = Active();
        var owed = Money.Zero(EurCcy);
        foreach (var i in loan.Schedule.Installments)
        {
            owed = owed.Plus(TotalDue(i));
        }

        var result = loan.ApplyPayment(Pid(), owed.Plus(Eur("5.00")), Due);
        result.Excess.Should().Be(Eur("5.00"));
        result.Applied.Should().Be(owed);
        loan.State.Should().Be(new PaidInFull(Due));
        loan.Outstanding.IsZero.Should().BeTrue();
    }

    [Fact]
    public void no_change_on_rejection()
    {
        var loan = Active();
        var before = loan.Schedule;
        var state = loan.State;
        var usd = new Money(10m, Currency.Of("USD"));
        var a = () => loan.ApplyPayment(Pid(), usd, Due);
        a.Should().Throw<CurrencyMismatch>();
        var b = () => loan.ApplyPayment(Pid(), Eur("0"), Due);
        b.Should().Throw<Exception>();
        var c = () => loan.ApplyPayment(Pid(), Eur("5"), D1.AddDays(-1));
        c.Should().Throw<ArgumentException>();
        loan.Schedule.Should().Be(before);
        loan.State.Should().Be(state);
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void draft_rejects_payment()
    {
        var draft = Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100.00"), new InterestRate(0m), new Term(2), Due);
        draft.PullEvents();
        var act = () => draft.ApplyPayment(Pid(), Eur("1"), Due);
        act.Should().Throw<IllegalTransition>();
        draft.PullEvents().Should().BeEmpty();
    }
}
