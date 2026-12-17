using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class MoneyTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly Currency USD = Currency.GetInstance("USD");
    private static readonly Currency JPY = Currency.GetInstance("JPY");

    private static decimal Dec(string v) => decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Money Eur(string v) => new(Dec(v), EUR);

    [Fact]
    public void rejects_nulls()
    {
        // A null amount cannot be expressed: decimal is a value type.
        Action act = () => _ = new Money(1m, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void rejects_negative_amount()
    {
        Action act = () => Eur("-0.01");
        act.Should().Throw<InvalidAmount>().WithMessage("Amount must not be negative: -0.01");
    }

    [Fact]
    public void rejects_too_many_decimals_instead_of_rounding()
    {
        Action eur = () => Eur("10.125");
        Action jpy = () => _ = new Money(1.5m, JPY);
        eur.Should().Throw<InvalidAmount>().WithMessage("Amount 10.125 has more than 2 decimals for EUR");
        jpy.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void pads_fewer_decimals()
    {
        Eur("10.1").Should().Be(Eur("10.10"));
        Eur("10.1").Amount.Scale.Should().Be(2);
        Eur("10.100").Amount.Should().Be(10.10m);
        Eur("10.100").Amount.Scale.Should().Be(2);
    }

    [Fact]
    public void plus_and_minus()
    {
        Eur("10.00").Plus(Eur("2.50")).Should().Be(Eur("12.50"));
        Eur("10.00").Minus(Eur("2.50")).Should().Be(Eur("7.50"));
        Eur("1.00").Minus(Eur("1.00")).IsZero().Should().BeTrue();
    }

    [Fact]
    public void minus_below_zero_is_invalid_amount()
    {
        Action act = () => Eur("1.00").Minus(Eur("1.01"));
        act.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void currency_mismatch()
    {
        var usd = new Money(1m, USD);
        Action plus = () => Eur("1").Plus(usd);
        Action minus = () => Eur("1").Minus(usd);
        Action compare = () => Eur("1").CompareTo(usd);
        plus.Should().Throw<CurrencyMismatch>().WithMessage("EUR vs USD");
        minus.Should().Throw<CurrencyMismatch>();
        compare.Should().Throw<CurrencyMismatch>();
    }

    [Fact]
    public void zero_and_positive()
    {
        Money.Zero(EUR).IsZero().Should().BeTrue();
        Money.Zero(EUR).IsPositive().Should().BeFalse();
        Eur("0.01").IsPositive().Should().BeTrue();
    }

    [Fact]
    public void compare_to_ignores_nothing_after_normalisation()
    {
        Eur("10.1").CompareTo(Eur("10.10")).Should().Be(0);
        Eur("10.00").CompareTo(Eur("10.01")).Should().BeNegative();
        Eur("10.02").CompareTo(Eur("10.01")).Should().BePositive();
    }

    [Fact]
    public void equality_and_hash_code()
    {
        Eur("10.1").GetHashCode().Should().Be(Eur("10.10").GetHashCode());
        Eur("1").Should().NotBe(new Money(1m, USD));
    }

    [Fact]
    public void times_rounds_with_given_mode()
    {
        Eur("0.05").Times(0.5m, RoundingMode.HalfUp).Should().Be(Eur("0.03"));
        Eur("0.05").Times(0.5m, RoundingMode.HalfEven).Should().Be(Eur("0.02"));
    }

    [Fact]
    public void times_negative_factor_is_invalid_amount()
    {
        Action act = () => Eur("1").Times(-1m, RoundingMode.HalfUp);
        act.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void to_string_shows_currency_and_amount()
    {
        Eur("10.1").ToString().Should().Contain("EUR").And.Contain("10.10");
        Eur("10.1").ToString().Should().Be("Money[amount=10.10, currency=EUR]");
    }
}
