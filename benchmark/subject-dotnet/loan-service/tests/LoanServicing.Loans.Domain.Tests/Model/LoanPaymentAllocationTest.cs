using System.Globalization;
using FluentAssertions;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;
using LoanServicing.Loans.Domain.Service;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class LoanPaymentAllocationTest
{
    private static readonly Currency Euro = Currency.GetInstance("EUR");
    private static readonly DateOnly Start = new(2025, 1, 1);
    private static readonly DateOnly FirstDue = new(2025, 2, 1);
    private static readonly DelinquencyPolicy Policy = DelinquencyPolicy.Standard;

    private static Money Eur(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Euro);

    private static PaymentId Payment() => new(Guid.NewGuid());

    /// <summary>1,200 EUR at 12% over 12 months: first installment interest is 12.00.</summary>
    private static Loan Active()
    {
        var loan = Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("1200"),
            new InterestRate(12m), new Term(12), FirstDue);
        loan.Activate(Start);
        return loan;
    }

    [Fact(DisplayName = "interest is paid before principal, oldest installment first")]
    public void Interest_then_principal()
    {
        var loan = Active();
        var first = loan.Schedule.Installments[0];
        first.InterestDue.Should().Be(Eur("12"));

        var partial = loan.ApplyPayment(Payment(), Eur("5"), FirstDue);
        var line = partial.Lines.Should().ContainSingle().Which;
        line.InstallmentNumber.Should().Be(1);
        line.Interest.Should().Be(Eur("5"));
        line.Principal.Should().Be(Money.Zero(Euro));
        loan.OutstandingBalance.Should().Be(Eur("1200"));

        var rest = first.InterestDue.Plus(first.PrincipalDue).Minus(Eur("5"));
        var finish = loan.ApplyPayment(Payment(), rest.Plus(Eur("1")), FirstDue);
        finish.Lines.Should().HaveCount(2);
        finish.Lines[0].InstallmentNumber.Should().Be(1);
        finish.Lines[0].Interest.Should().Be(Eur("7"));
        finish.Lines[0].Principal.Should().Be(first.PrincipalDue);
        finish.Lines[1].InstallmentNumber.Should().Be(2);
        finish.Lines[1].Interest.Should().Be(Eur("1"));
        loan.Schedule.OldestUnsettled()!.Number.Should().Be(2);
    }

    [Fact(DisplayName = "paying the whole schedule plus extra settles the loan and returns the excess")]
    public void Excess_on_overpayment()
    {
        var loan = Active();
        var total = Money.Zero(Euro);
        foreach (var installment in loan.Schedule.Installments)
        {
            total = total.Plus(installment.PrincipalDue).Plus(installment.InterestDue);
        }

        var result = loan.ApplyPayment(Payment(), total.Plus(Eur("42.50")), FirstDue);
        result.Applied.Should().Be(total);
        result.Excess.Should().Be(Eur("42.50"));
        result.Lines.Should().HaveCount(12);
        loan.State.Should().Be(new LoanState.PaidInFull(FirstDue));
        loan.OutstandingBalance.Should().Be(Money.Zero(Euro));
    }

    [Fact(DisplayName = "a loan stays active when only the principal is repaid but interest remains due")]
    public void Not_paid_in_full_while_interest_remains()
    {
        var loan = Active();
        var principalOnly = Money.Zero(Euro);
        foreach (var installment in loan.Schedule.Installments)
        {
            principalOnly = principalOnly.Plus(installment.PrincipalDue);
        }

        loan.ApplyPayment(Payment(), principalOnly, FirstDue);
        loan.State.Should().Be(new LoanState.Active(Start));
    }

    [Fact(DisplayName = "29 days past due is not delinquent; 30 days is")]
    public void Delinquency_threshold()
    {
        var almost = Active();
        almost.EvaluateDelinquency(FirstDue.AddDays(29), Policy);
        almost.State.Should().Be(new LoanState.Active(Start));

        var late = Active();
        late.EvaluateDelinquency(FirstDue.AddDays(30), Policy);
        late.State.Should().Be(new LoanState.Delinquent(FirstDue.AddDays(30), 30));
    }

    [Fact(DisplayName = "a delinquent loan is cured when it drops below the threshold")]
    public void Cure_when_paid_up()
    {
        var loan = Active();
        var late = FirstDue.AddDays(45);
        loan.EvaluateDelinquency(late, Policy);
        loan.State.Should().BeOfType<LoanState.Delinquent>();

        loan.EvaluateDelinquency(late, Policy);
        loan.State.Should().BeOfType<LoanState.Delinquent>();

        var first = loan.Schedule.Installments[0];
        loan.ApplyPayment(Payment(), first.PrincipalDue.Plus(first.InterestDue), late);
        var recheck = FirstDue.AddMonths(1).AddDays(10);
        loan.EvaluateDelinquency(recheck, Policy);
        loan.State.Should().Be(new LoanState.Active(recheck));
    }

    [Fact(DisplayName = "evaluating delinquency does nothing for draft, paid in full or closed loans")]
    public void Evaluate_ignored_in_other_states()
    {
        var far = FirstDue.AddYears(5);
        var draft = Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("10"),
            new InterestRate(0m), new Term(1), FirstDue);
        draft.EvaluateDelinquency(far, Policy);
        draft.State.Should().Be(new LoanState.Draft());

        var paid = Active();
        paid.ApplyPayment(Payment(), Eur("5000"), Start);
        paid.EvaluateDelinquency(far, Policy);
        paid.State.Should().Be(new LoanState.PaidInFull(Start));

        paid.Close(Start);
        paid.EvaluateDelinquency(far, Policy);
        paid.State.Should().Be(new LoanState.Closed(Start));
    }

    [Fact(DisplayName = "an active loan not yet due is never delinquent")]
    public void Not_due_yet()
    {
        var loan = Active();
        loan.EvaluateDelinquency(Start.AddDays(10), Policy);
        loan.State.Should().Be(new LoanState.Active(Start));
    }

    [Fact(DisplayName = "events are recorded in order and PullEvents drains them")]
    public void Events_are_recorded_and_drained()
    {
        var loan = Active();
        loan.EvaluateDelinquency(FirstDue.AddDays(30), Policy);
        loan.ApplyPayment(Payment(), Eur("5000"), FirstDue.AddDays(31));
        loan.Close(FirstDue.AddDays(32));

        var events = loan.PullEvents();
        events.Select(e => e.GetType()).Should().Equal(
            typeof(LoanOriginated), typeof(LoanActivated), typeof(LoanDelinquent), typeof(PaymentApplied),
            typeof(LoanPaidInFull), typeof(LoanClosed));
        events.Should().OnlyContain(e => e.LoanId == loan.Id);
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact(DisplayName = "curing records LoanCured")]
    public void Cure_records_event()
    {
        var loan = Active();
        loan.MarkDelinquent(FirstDue, 30);
        loan.PullEvents();
        loan.Cure(FirstDue);
        loan.PullEvents().Should().ContainSingle().Which.Should().BeOfType<LoanCured>();
    }

    [Fact(DisplayName = "version starts at zero")]
    public void Version_starts_at_zero() => Active().Version.Should().Be(0L);
}
