using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class CurrencyTest
{
    [Theory]
    [InlineData("EUR", 2)]
    [InlineData("USD", 2)]
    [InlineData("JPY", 0)]
    [InlineData("BHD", 3)]
    [InlineData("CLF", 4)]
    [InlineData("XAU", -1)]
    public void default_fraction_digits_follow_iso_4217(string code, int digits)
    {
        Currency.Of(code).DefaultFractionDigits.Should().Be(digits);
        Currency.Of(code).Code.Should().Be(code);
        Currency.Of(code).ToString().Should().Be(code);
    }

    [Fact]
    public void instances_are_cached()
    {
        Currency.Of("EUR").Should().BeSameAs(Currency.Of("EUR"));
    }

    [Theory]
    [InlineData("ZZZ")]
    [InlineData("eur")]
    [InlineData("")]
    public void unknown_or_lower_case_code_is_rejected(string code)
    {
        var act = () => Currency.Of(code);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void null_code_is_rejected()
    {
        var act = () => Currency.Of(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void money_in_a_currency_without_fraction_digits_is_rejected()
    {
        var act = () => new Money(1m, Currency.Of("XAU"));
        act.Should().Throw<InvalidAmount>().WithMessage("*no default fraction digits*");
    }
}
