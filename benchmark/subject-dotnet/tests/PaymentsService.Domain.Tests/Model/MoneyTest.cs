using FluentAssertions;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Tests.Model;

public class MoneyTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Currency Jpy = Currency.Of("JPY");

    [Fact]
    public void PadsMissingDecimalsSoEqualAmountsAreEqual()
    {
        new Money(10.1m, Eur).Should().Be(new Money(10.10m, Eur));
        new Money(10.1m, Eur).Amount.ToString(System.Globalization.CultureInfo.InvariantCulture).Should().Be("10.10");
        new Money(10.1m, Eur).ToString().Should().Be("10.10 EUR");
    }

    [Fact]
    public void NeverRoundsAnAmountWithTooManyDecimals()
    {
        var tooPrecise = () => new Money(10.001m, Eur);
        var fraction = () => new Money(10.5m, Jpy);
        tooPrecise.Should().Throw<InvalidPayment>();
        fraction.Should().Throw<InvalidPayment>();
        new Money(10m, Jpy).Amount.ToString(System.Globalization.CultureInfo.InvariantCulture).Should().Be("10");
    }

    [Fact]
    public void AddsAndSubtractsInTheSameCurrencyOnly()
    {
        var a = new Money(80.00m, Eur);
        var b = new Money(20.00m, Eur);
        a.Plus(b).Should().Be(new Money(100.00m, Eur));
        a.Minus(b).Should().Be(new Money(60.00m, Eur));
        var plus = () => a.Plus(new Money(1m, Jpy));
        var compare = () => a.CompareTo(new Money(1m, Jpy));
        plus.Should().Throw<InvalidPayment>();
        compare.Should().Throw<InvalidPayment>();
    }

    [Fact]
    public void KnowsItsSign()
    {
        Money.Zero(Eur).IsZero.Should().BeTrue();
        Money.Zero(Eur).IsPositive.Should().BeFalse();
        new Money(0.01m, Eur).IsPositive.Should().BeTrue();
    }
}
