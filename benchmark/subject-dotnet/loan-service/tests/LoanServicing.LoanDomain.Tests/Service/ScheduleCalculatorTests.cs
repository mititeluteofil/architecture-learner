using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Tests.Service;

public class ScheduleCalculatorTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly Currency JPY = Currency.GetInstance("JPY");
    private static readonly DateOnly FIRST = new(2025, 1, 10);

    private static decimal Dec(string v) => decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Money Eur(string v) => new(Dec(v), EUR);

    private static RepaymentSchedule Schedule(string principal, string rate, int months, DateOnly first) =>
        RepaymentSchedule.Annuity(Eur(principal), InterestRate.OfPercent(rate), new Term(months), first);

    [Fact]
    public void thousand_at_twelve_percent_over_three_months()
    {
        IReadOnlyList<Installment> list = Schedule("1000.00", "12", 3, FIRST).Installments;
        list.Select(i => i.PrincipalDue).Should().Equal(Eur("330.02"), Eur("333.32"), Eur("336.66"));
        list.Select(i => i.InterestDue).Should().Equal(Eur("10.00"), Eur("6.70"), Eur("3.37"));
        list.Select(i => i.Number).Should().Equal(1, 2, 3);
        list.Should().OnlyContain(i => !i.IsSettled());
    }

    [Fact]
    public void zero_rate_splits_principal_evenly_with_remainder_on_last()
    {
        IReadOnlyList<Installment> list = Schedule("100.00", "0", 3, FIRST).Installments;
        list.Select(i => i.PrincipalDue).Should().Equal(Eur("33.33"), Eur("33.33"), Eur("33.34"));
        list.Should().OnlyContain(i => i.InterestDue.IsZero());
    }

    [Fact]
    public void interest_rounds_half_even()
    {
        // 10.50 at 12% a year: first month interest is exactly 0.105, a tie, which rounds to the even 0.10
        // (HALF_UP would give 0.11).
        Schedule("10.50", "12", 2, FIRST).Installments[0].InterestDue.Should().Be(Eur("0.10"));
        // 10.30 at 12%: 0.103 -> 0.10 (not a tie); 10.50 -> 0.10 shows the tie goes to even
        Schedule("10.30", "12", 2, FIRST).Installments[0].InterestDue.Should().Be(Eur("0.10"));
        // 10.70 at 12%: exactly 0.107; and 0.5 tie on an odd digit: 11.50 -> 0.115 -> 0.12
        Schedule("11.50", "12", 2, FIRST).Installments[0].InterestDue.Should().Be(Eur("0.12"));
    }

    [Fact]
    public void tiny_loan_never_goes_negative_and_sums_exactly()
    {
        RepaymentSchedule s = Schedule("0.01", "100", 360, FIRST);
        s.Installments.Should().HaveCount(360);
        s.OutstandingPrincipal().Should().Be(Eur("0.01"));
        s.Installments.Should().OnlyContain(i => i.PrincipalDue.Amount >= 0m);
    }

    [Fact]
    public void month_end_due_dates_come_from_the_first_due_date()
    {
        IReadOnlyList<Installment> list = Schedule("300.00", "5", 4, new DateOnly(2025, 1, 31)).Installments;
        list.Select(i => i.DueDate).Should().Equal(
            new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 31), new DateOnly(2025, 4, 30));
    }

    [Fact]
    public void leap_year_february()
    {
        IReadOnlyList<Installment> list = Schedule("300.00", "5", 2, new DateOnly(2024, 1, 31)).Installments;
        list[1].DueDate.Should().Be(new DateOnly(2024, 2, 29));
    }

    [Fact]
    public void zero_decimal_currency()
    {
        var principal = new Money(1000m, JPY);
        RepaymentSchedule s = RepaymentSchedule.Annuity(principal, InterestRate.OfPercent("6"), new Term(12), FIRST);
        s.OutstandingPrincipal().Should().Be(principal);
        s.Installments[0].PrincipalDue.Amount.Scale.Should().Be(0);
    }

    [Fact]
    public void rejects_non_positive_principal()
    {
        Action act = () => RepaymentSchedule.Annuity(Money.Zero(EUR), InterestRate.OfPercent("5"), new Term(3), FIRST);
        act.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void rate_and_term_bounds()
    {
        Action low = () => InterestRate.OfPercent("-0.01");
        Action high = () => InterestRate.OfPercent("100.01");
        Action zero = () => _ = new Term(0);
        Action tooLong = () => _ = new Term(361);
        low.Should().Throw<ArgumentException>();
        high.Should().Throw<ArgumentException>();
        zero.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
        new Term(360).Months.Should().Be(360);
        InterestRate.OfPercent("100").AnnualPercent.Should().Be(100m);
    }

    [Fact]
    public void delinquency_threshold_is_inclusive()
    {
        DelinquencyPolicy policy = DelinquencyPolicy.Standard();
        policy.ThresholdDays.Should().Be(30);
        policy.IsDelinquent(29).Should().BeFalse();
        policy.IsDelinquent(30).Should().BeTrue();
        Action act = () => _ = new DelinquencyPolicy(0);
        act.Should().Throw<ArgumentException>();
    }

    // .NET only: values taken from the JDK 21 run of the Java ScheduleCalculator (DECIMAL128 maths).
    // level, first principal/interest, last principal/interest, total interest.
    [Theory]
    [InlineData("EUR", "1000.00", "12", 3, "340.02", "330.02", "10.00", "336.66", "3.37", "20.07")]
    [InlineData("EUR", "250000.00", "5", 360, "1342.05", "300.38", "1041.67", "1339.75", "5.58", "233141.28")]
    [InlineData("EUR", "123456.78", "7.35", 347, "859.45", "103.28", "756.17", "851.69", "5.22", "174769.83")]
    [InlineData("EUR", "10000000.00", "100", 360, "833333.33", "0.00", "833333.33", "10000000.00", "833333.33", "299999998.80")]
    [InlineData("EUR", "0.01", "100", 360, "0.00", "0.00", "0.00", "0.01", "0.00", "0.00")]
    [InlineData("JPY", "1000", "6", 12, "86", "81", "5", "87", "0", "33")]
    [InlineData("EUR", "9999999.99", "0.01", 359, "27896.96", "27813.63", "83.33", "27895.53", "0.23", "15007.45")]
    [InlineData("KWD", "1234.567", "3.333", 7, "178.332", "174.903", "3.429", "177.836", "0.494", "13.755")]
    public void schedule_matches_the_jdk_golden_values(
        string currency, string principal, string rate, int months, string level,
        string firstPrincipal, string firstInterest, string lastPrincipal, string lastInterest, string totalInterest)
    {
        Currency c = Currency.GetInstance(currency);
        Money M(string v) => new(Dec(v), c);
        RepaymentSchedule s = RepaymentSchedule.Annuity(M(principal), InterestRate.OfPercent(rate), new Term(months), FIRST);

        Installment first = s.Installments[0];
        Installment last = s.Installments[^1];
        first.PrincipalDue.Plus(first.InterestDue).Should().Be(M(level));
        first.PrincipalDue.Should().Be(M(firstPrincipal));
        first.InterestDue.Should().Be(M(firstInterest));
        last.PrincipalDue.Should().Be(M(lastPrincipal));
        last.InterestDue.Should().Be(M(lastInterest));
        s.Installments.Aggregate(Money.Zero(c), (sum, i) => sum.Plus(i.InterestDue)).Should().Be(M(totalInterest));
        s.OutstandingPrincipal().Should().Be(M(principal));
    }
}
