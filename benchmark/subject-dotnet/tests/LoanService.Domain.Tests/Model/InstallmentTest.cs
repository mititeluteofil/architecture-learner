using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class InstallmentTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly Currency UsdCcy = Currency.Of("USD");
    private static readonly DateOnly Due = new(2025, 2, 10);

    private static Money Eur(string a) => new(decimal.Parse(a, CultureInfo.InvariantCulture), EurCcy);

    private static Installment Make(string pDue, string iDue, string pPaid, string iPaid) =>
        new(1, Due, Eur(pDue), Eur(iDue), Eur(pPaid), Eur(iPaid));

    [Fact]
    public void settled_only_when_everything_is_paid()
    {
        Installment.Due(1, Due, Eur("10"), Eur("1")).IsSettled.Should().BeFalse();
        Make("10", "1", "10", "0").IsSettled.Should().BeFalse();
        Make("10", "1", "10", "1").IsSettled.Should().BeTrue();
    }

    [Fact]
    public void zero_due_is_settled()
    {
        Installment.Due(1, Due, Eur("0"), Eur("0")).IsSettled.Should().BeTrue();
    }

    [Fact]
    public void paid_within_due()
    {
        var a = () => Make("10", "1", "10.01", "0");
        a.Should().Throw<ArgumentException>();
        var b = () => Make("10", "1", "0", "1.01");
        b.Should().Throw<ArgumentException>();
        var c = () => Make("10", "1", "-0.01", "0");
        c.Should().Throw<ArgumentException>();
        var d = () => Make("-1", "1", "0", "0");
        d.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void one_currency()
    {
        var usd = new Money(0m, UsdCcy);
        var act = () => new Installment(1, Due, Eur("10"), Eur("1"), usd, usd);
        act.Should().Throw<CurrencyMismatch>();
    }

    [Fact]
    public void number_and_date()
    {
        var act = () => Installment.Due(0, Due, Eur("1"), Eur("0"));
        act.Should().Throw<ArgumentException>();
        // DateOnly is a non-nullable value type: a null date cannot be passed.
        typeof(Installment).GetMethod(nameof(Installment.Due))!.GetParameters()[1].ParameterType.Should().Be(typeof(DateOnly));
    }
}
