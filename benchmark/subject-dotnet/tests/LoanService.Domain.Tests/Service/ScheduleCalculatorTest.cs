using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Service;

public class ScheduleCalculatorTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Currency Jpy = Currency.Of("JPY");
    private static readonly DateOnly First = new(2025, 2, 10);

    private static Money M(string a, Currency c) => new(decimal.Parse(a, CultureInfo.InvariantCulture), c);

    private static InterestRate Rate(string percent) => new(decimal.Parse(percent, CultureInfo.InvariantCulture));

    private static Money PrincipalSum(IReadOnlyList<Installment> list, Currency c)
    {
        var total = Money.Zero(c);
        foreach (var i in list)
        {
            total = total.Plus(i.PrincipalDue);
        }

        return total;
    }

    [Fact]
    public void known_annuity_figures()
    {
        var list = ScheduleCalculator.Annuity(M("100000.00", Eur), Rate("6"), new Term(12), First);
        list.Should().HaveCount(12);
        list[0].InterestDue.Should().Be(M("500.00", Eur));
        list[0].PrincipalDue.Should().Be(M("8106.64", Eur));
        foreach (var i in list.Take(11))
        {
            i.PrincipalDue.Plus(i.InterestDue).Should().Be(M("8606.64", Eur));
        }

        PrincipalSum(list, Eur).Should().Be(M("100000.00", Eur));
    }

    [Fact]
    public void zero_rate()
    {
        var list = ScheduleCalculator.Annuity(M("1200.00", Eur), Rate("0"), new Term(12), First);
        list.Should().AllSatisfy(i =>
        {
            i.PrincipalDue.Should().Be(M("100.00", Eur));
            i.InterestDue.Should().Be(M("0.00", Eur));
        });
    }

    [Fact]
    public void zero_rate_remainder()
    {
        var list = ScheduleCalculator.Annuity(M("100.00", Eur), Rate("0"), new Term(3), First);
        list[0].PrincipalDue.Should().Be(M("33.33", Eur));
        list[2].PrincipalDue.Should().Be(M("33.34", Eur));
    }

    [Fact]
    public void one_month_term()
    {
        var list = ScheduleCalculator.Annuity(M("1000.00", Eur), Rate("12"), new Term(1), First);
        list.Should().HaveCount(1);
        list[0].PrincipalDue.Should().Be(M("1000.00", Eur));
        list[0].InterestDue.Should().Be(M("10.00", Eur));
    }

    [Fact]
    public void jpy()
    {
        var list = ScheduleCalculator.Annuity(M("100000", Jpy), Rate("12"), new Term(3), First);
        list[0].InterestDue.Should().Be(M("1000", Jpy));
        PrincipalSum(list, Jpy).Should().Be(M("100000", Jpy));
        list.Should().AllSatisfy(i => i.PrincipalDue.Amount.Scale.Should().Be(0));
    }

    [Fact]
    public void month_end_dates()
    {
        var list = ScheduleCalculator.Annuity(M("100.00", Eur), Rate("5"), new Term(4), new DateOnly(2025, 1, 31));
        list.Select(i => i.DueDate).Should().Equal(
            new DateOnly(2025, 1, 31), new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 31), new DateOnly(2025, 4, 30));
        list.Select(i => i.Number).Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public void tiny_principal_long_term()
    {
        var list = ScheduleCalculator.Annuity(M("0.01", Eur), Rate("5"), new Term(360), First);
        list.Should().HaveCount(360);
        PrincipalSum(list, Eur).Should().Be(M("0.01", Eur));
        list.Should().AllSatisfy(i =>
        {
            i.PrincipalDue.IsNegative.Should().BeFalse();
            i.InterestDue.IsNegative.Should().BeFalse();
        });
    }

    /// <summary>
    /// Java multiplies by the 34-digit monthly factor exactly: 1.20 * 5/1200 = 0.0050...04 rounds to
    /// 0.01. A 28-digit <c>decimal</c> would lose the tail and round the exact 0.005 to 0.00.
    /// </summary>
    [Fact]
    public void interest_matches_java_decimal128_at_a_rounding_midpoint()
    {
        var list = ScheduleCalculator.Annuity(M("1.20", Eur), Rate("5"), new Term(12), First);
        list[0].InterestDue.Should().Be(M("0.01", Eur));
    }
}
