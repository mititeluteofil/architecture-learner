using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>.NET only: the text of an amount reaches API clients, so it must read like <c>BigDecimal.toString()</c>.</summary>
public class DecimalTextTests
{
    [Theory]
    [InlineData("0", "0")]
    [InlineData("1250.00", "1250.00")]
    [InlineData("-5.00", "-5.00")]
    [InlineData("0.000001", "0.000001")]
    [InlineData("0.0000001", "1E-7")]
    [InlineData("0.000000000000000001", "1E-18")]
    [InlineData("0.0000001234", "1.234E-7")]
    [InlineData("-0.0000001234", "-1.234E-7")]
    [InlineData("0.0000000", "0E-7")]
    [InlineData("0.00", "0.00")]
    [InlineData("123456789012345.123456789012", "123456789012345.123456789012")]
    public void formats_like_a_big_decimal(string input, string expected)
    {
        DecimalText.Format(decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);
    }

    [Fact]
    public void negative_zero_prints_without_a_sign()
    {
        DecimalText.Format(decimal.Negate(0.00m)).Should().Be("0.00");
    }

    [Fact]
    public void an_error_message_prints_a_tiny_amount_with_an_exponent()
    {
        FluentActions.Invoking(() => new Money(0.0000001m, Currency.GetInstance("EUR")))
            .Should().Throw<InvalidAmount>().WithMessage("Amount 1E-7 has more than 2 decimals for EUR");
    }
}
