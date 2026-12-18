using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class MoneyTest
{
    private static readonly Currency Euro = Currency.Of("EUR");
    private static readonly Currency Usd = Currency.Of("USD");

    private static Money Eur(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Euro);

    [Fact]
    public void money_cannot_be_created_without_an_amount_or_currency()
    {
        // A decimal amount cannot be null: the type itself rules it out.
        typeof(Money).GetProperty(nameof(Money.Amount))!.PropertyType.Should().Be(typeof(decimal));
        var act = () => new Money(1m, null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void amount_with_too_many_decimals_is_rejected()
    {
        var a = () => Eur("10.125");
        a.Should().Throw<InvalidAmount>();
        var b = () => new Money(1.5m, Currency.Of("JPY"));
        b.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void amount_with_fewer_decimals_is_padded()
    {
        Eur("10.1").Should().Be(Eur("10.10"));
        Eur("10.1").Amount.Should().Be(10.10m);
        ((int)Eur("10.1").Amount.Scale).Should().Be(2);
        ((int)Eur("10.100").Amount.Scale).Should().Be(2);
        Eur("10.100").Amount.Should().Be(10.10m);
        Eur("10").GetHashCode().Should().Be(Eur("10.00").GetHashCode());
    }

    [Fact]
    public void adding_money_of_the_same_currency_sums_the_amounts()
    {
        var sum = Eur("10.12").Plus(Eur("10.13"));
        sum.Amount.Should().Be(20.25m);
        sum.Currency.Should().Be(Euro);
    }

    [Fact]
    public void subtracting_money_of_the_same_currency_yields_the_difference()
    {
        Eur("10.13").Minus(Eur("10.12")).Amount.Should().Be(0.01m);
    }

    [Fact]
    public void subtracting_below_zero_yields_a_negative_amount()
    {
        Eur("10.12").Minus(Eur("10.13")).Amount.Should().Be(-0.01m);
    }

    [Fact]
    public void arithmetic_across_different_currencies_is_rejected()
    {
        var other = new Money(10.12m, Usd);
        var plus = () => Eur("10.12").Plus(other);
        plus.Should().Throw<CurrencyMismatch>();
        var minus = () => Eur("10.12").Minus(other);
        minus.Should().Throw<CurrencyMismatch>();
    }

    [Fact]
    public void comparing_money_across_different_currencies_is_rejected()
    {
        var other = new Money(10.12m, Usd);
        var act = () => Eur("10.12").CompareTo(other);
        act.Should().Throw<CurrencyMismatch>();
    }

    [Fact]
    public void compare_to_orders_money_by_amount_within_one_currency()
    {
        Eur("10.12").CompareTo(Eur("10.13")).Should().BeNegative();
        Eur("10.13").CompareTo(Eur("10.12")).Should().BePositive();
        Eur("10.1").CompareTo(Eur("10.10")).Should().Be(0);
    }

    [Fact]
    public void is_zero_and_is_positive_reflect_the_amount()
    {
        Eur("10.12").IsZero.Should().BeFalse();
        Eur("0.00").IsZero.Should().BeTrue();
        Money.Zero(Euro).IsZero.Should().BeTrue();
        Eur("0.01").IsPositive.Should().BeTrue();
        Eur("0").IsPositive.Should().BeFalse();
        Eur("-1").IsPositive.Should().BeFalse();
    }

    [Fact]
    public void money_with_same_amount_but_different_currency_are_not_equal()
    {
        Eur("10.12").Should().NotBe(new Money(10.12m, Usd));
    }

    [Fact]
    public void times_rounds_with_the_mode_passed_in()
    {
        Eur("10.00").Times(0.0125m, MidpointRounding.AwayFromZero).Amount.Should().Be(0.13m);
        Eur("10.00").Times(0.0125m, MidpointRounding.ToEven).Amount.Should().Be(0.12m);
    }

    [Fact]
    public void to_string_shows_currency_code_and_amount()
    {
        Eur("10.12").ToString().Should().Contain("EUR").And.Contain("10.12");
    }
}
