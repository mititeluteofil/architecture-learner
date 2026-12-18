using System.Globalization;
using FluentAssertions;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class RepaymentScheduleTest
{
    private static readonly Currency Euro = Currency.GetInstance("EUR");

    private static Money Eur(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Euro);

    private static RepaymentSchedule Schedule(string principal, string percent, int months, DateOnly firstDue) =>
        RepaymentSchedule.Annuity(Eur(principal), new InterestRate(decimal.Parse(percent, CultureInfo.InvariantCulture)),
            new Term(months), firstDue);

    private static Money PaymentOf(Installment i) => i.PrincipalDue.Plus(i.InterestDue);

    [Fact(DisplayName = "10,000 EUR at 6% over 12 months pays 860.66 a month")]
    public void Known_annuity()
    {
        var schedule = Schedule("10000", "6", 12, new DateOnly(2025, 2, 1));
        schedule.Installments.Should().HaveCount(12);
        PaymentOf(schedule.Installments[0]).Should().Be(Eur("860.66"));
        PaymentOf(schedule.Installments[10]).Should().Be(Eur("860.66"));
        schedule.Installments[0].InterestDue.Should().Be(Eur("50"));
        schedule.OutstandingPrincipal().Should().Be(Eur("10000"));
    }

    [Fact(DisplayName = "the last installment absorbs the rounding remainder and principal sums exactly")]
    public void Last_absorbs_remainder()
    {
        var schedule = Schedule("10000", "6", 12, new DateOnly(2025, 2, 1));
        var total = Money.Zero(Euro);
        foreach (var installment in schedule.Installments)
        {
            total = total.Plus(installment.PrincipalDue);
        }

        total.Should().Be(Eur("10000"));
        PaymentOf(schedule.Installments[11]).Amount.Should().BeInRange(860.00m, 861.50m);
    }

    [Fact(DisplayName = "a zero rate splits the principal evenly with no interest")]
    public void Zero_rate()
    {
        var schedule = Schedule("1200", "0", 12, new DateOnly(2025, 2, 1));
        foreach (var installment in schedule.Installments)
        {
            installment.PrincipalDue.Should().Be(Eur("100"));
            installment.InterestDue.Should().Be(Money.Zero(Euro));
        }
    }

    [Fact(DisplayName = "principal is capped at the remaining balance when the payment rounds up past it")]
    public void Capped_at_balance()
    {
        var schedule = Schedule("1.81", "0", 360, new DateOnly(2025, 2, 1));
        var total = Money.Zero(Euro);
        foreach (var installment in schedule.Installments)
        {
            installment.PrincipalDue.Amount.Should().BeGreaterThanOrEqualTo(0m);
            total = total.Plus(installment.PrincipalDue);
        }

        total.Should().Be(Eur("1.81"));
    }

    [Fact(DisplayName = "due dates are first due plus i-1 months, so 31 January does not drift to the 28th")]
    public void Due_dates_do_not_drift()
    {
        var schedule = Schedule("1200", "0", 4, new DateOnly(2025, 1, 31));
        schedule.Installments.Select(i => i.DueDate).Should().Equal(
            new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 31), new DateOnly(2025, 4, 30));
    }

    [Fact(DisplayName = "oldest unsettled is the first installment until it is paid")]
    public void Oldest_unsettled()
    {
        var schedule = Schedule("1200", "0", 12, new DateOnly(2025, 2, 1));
        schedule.OldestUnsettled()!.Number.Should().Be(1);
    }

    [Fact(DisplayName = "interest rate and term reject out-of-range values")]
    public void Value_validation()
    {
        var negative = () => new InterestRate(-0.01m);
        var tooHigh = () => new InterestRate(100.01m);
        negative.Should().Throw<ArgumentOutOfRangeException>();
        tooHigh.Should().Throw<ArgumentOutOfRangeException>();
        new InterestRate(100m).AnnualPercent.Should().Be(100m);
        var zero = () => new Term(0);
        var tooLong = () => new Term(361);
        zero.Should().Throw<ArgumentOutOfRangeException>();
        tooLong.Should().Throw<ArgumentOutOfRangeException>();
        new Term(360).Months.Should().Be(360);
    }
}
