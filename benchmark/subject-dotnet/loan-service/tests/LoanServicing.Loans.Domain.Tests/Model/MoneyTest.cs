using FluentAssertions;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class MoneyTest
{
    private readonly Currency _euro = Currency.GetInstance("EUR");
    private readonly Currency _usd = Currency.GetInstance("USD");

    private Money Eur(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), _euro);

    [Fact(DisplayName = "money cannot be created without an amount or currency")]
    public void Money_cannot_be_created_without_an_amount_or_currency()
    {
        // a decimal amount cannot be null in .NET; only the currency can be missing
        var act = () => new Money(1m, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact(DisplayName = "an amount with more decimals than the currency allows is rejected, never rounded")]
    public void Too_many_decimals_is_rejected()
    {
        var tooPrecise = () => Eur("10.125");
        tooPrecise.Should().Throw<InvalidAmount>();
        Eur("10.100").Amount.Should().Be(10.1m);
        var yen = () => new Money(1.5m, Currency.GetInstance("JPY"));
        yen.Should().Throw<InvalidAmount>();
    }

    [Fact(DisplayName = "trailing zeros are normalised so equal amounts are equal")]
    public void Equal_regardless_of_input_scale()
    {
        Eur("10.1").Should().Be(Eur("10.10"));
        Eur("10.1").GetHashCode().Should().Be(Eur("10.10").GetHashCode());
        Eur("100").Should().Be(Eur("100.00"));
    }

    [Fact(DisplayName = "adding money of the same currency sums the amounts")]
    public void Plus_sums() => Eur("10.12").Plus(Eur("10.13")).Should().Be(Eur("20.25"));

    [Fact(DisplayName = "subtracting money of the same currency yields the difference")]
    public void Minus_yields_difference() => Eur("10.13").Minus(Eur("10.12")).Should().Be(Eur("0.01"));

    [Fact(DisplayName = "arithmetic across different currencies is rejected")]
    public void Arithmetic_across_currencies_is_rejected()
    {
        var other = new Money(1m, _usd);
        var plus = () => Eur("1").Plus(other);
        var minus = () => Eur("1").Minus(other);
        plus.Should().Throw<CurrencyMismatch>();
        minus.Should().Throw<CurrencyMismatch>();
    }

    [Fact(DisplayName = "times rounds with the supplied mode")]
    public void Times_rounds_with_mode()
    {
        Eur("10").Times(0.125m, MidpointRounding.ToEven).Should().Be(Eur("1.25"));
        Eur("1").Times(2.345m, MidpointRounding.AwayFromZero).Should().Be(Eur("2.35"));
        Eur("1").Times(2.345m, MidpointRounding.ToEven).Should().Be(Eur("2.34"));
    }

    [Fact(DisplayName = "zero and isPositive")]
    public void Zero_and_is_positive()
    {
        Money.Zero(_euro).IsPositive.Should().BeFalse();
        Eur("0.01").IsPositive.Should().BeTrue();
        Eur("-0.01").IsPositive.Should().BeFalse();
    }

    [Fact(DisplayName = "money with same amount but different currency are not equal")]
    public void Different_currency_not_equal() => Eur("10").Should().NotBe(new Money(10m, _usd));
}
