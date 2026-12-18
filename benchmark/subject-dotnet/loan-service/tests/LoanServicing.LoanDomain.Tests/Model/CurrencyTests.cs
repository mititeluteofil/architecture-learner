using FluentAssertions;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class CurrencyTests
{
    [Theory]
    [InlineData("EUR", 2)]
    [InlineData("USD", 2)]
    [InlineData("JPY", 0)]
    [InlineData("KRW", 0)]
    [InlineData("KWD", 3)]
    [InlineData("BHD", 3)]
    [InlineData("CLF", 4)]
    [InlineData("XXX", -1)]
    [InlineData("XAU", -1)]
    public void default_fraction_digits_follow_the_jdk_table(string code, int digits)
    {
        Currency.GetInstance(code).DefaultFractionDigits.Should().Be(digits);
        Currency.GetInstance(code).CurrencyCode.Should().Be(code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("eur")]
    [InlineData("EURO")]
    [InlineData("ZZZ")]
    public void unknown_codes_are_rejected(string code)
    {
        Action act = () => Currency.GetInstance(code);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void null_code_is_rejected()
    {
        Action act = () => Currency.GetInstance(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void instances_are_equal_by_code()
    {
        Currency.GetInstance("EUR").Should().Be(Currency.GetInstance("EUR"));
        Currency.GetInstance("EUR").Should().NotBe(Currency.GetInstance("USD"));
        Currency.GetInstance("EUR").ToString().Should().Be("EUR");
    }

    [Fact]
    public void undefined_digits_currency_is_treated_as_zero_decimals()
    {
        var xxx = Currency.GetInstance("XXX");
        new Money(5m, xxx).Amount.Scale.Should().Be(0);
    }
}
