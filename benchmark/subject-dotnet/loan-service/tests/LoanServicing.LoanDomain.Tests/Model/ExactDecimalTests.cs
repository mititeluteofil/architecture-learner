using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class ExactDecimalTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");

    [Fact]
    public void multiplication_rounds_once_not_twice()
    {
        // 0.05 * 0.5000000000000000000000000001 = 0.02500000000000000000000000005 -> HALF_EVEN gives 0.03.
        var money = new Money(0.05m, EUR);
        money.Times(0.5000000000000000000000000001m, RoundingMode.HalfEven).Should().Be(new Money(0.03m, EUR));
    }

    [Theory]
    [InlineData(RoundingMode.Up, "0.01")]
    [InlineData(RoundingMode.Ceiling, "0.01")]
    [InlineData(RoundingMode.Down, "0.00")]
    [InlineData(RoundingMode.Floor, "0.00")]
    [InlineData(RoundingMode.HalfUp, "0.00")]
    [InlineData(RoundingMode.HalfDown, "0.00")]
    [InlineData(RoundingMode.HalfEven, "0.00")]
    public void all_modes_on_a_tiny_positive_value(RoundingMode mode, string expected)
    {
        ExactDecimal.SetScale(0.004m, 2, mode).ToString(CultureInfo.InvariantCulture).Should().Be(expected);
    }

    [Theory]
    [InlineData(RoundingMode.Up, "-0.01")]
    [InlineData(RoundingMode.Ceiling, "0.00")]
    [InlineData(RoundingMode.Floor, "-0.01")]
    [InlineData(RoundingMode.Down, "0.00")]
    public void directed_modes_on_a_tiny_negative_value(RoundingMode mode, string expected)
    {
        ExactDecimal.SetScale(-0.004m, 2, mode).ToString(CultureInfo.InvariantCulture).Should().Be(expected);
    }

    [Fact]
    public void unnecessary_throws_only_when_rounding_is_needed()
    {
        var money = new Money(2.50m, EUR);
        money.Times(2m, RoundingMode.Unnecessary).Should().Be(new Money(5m, EUR));
        Action act = () => new Money(0.05m, EUR).Times(0.5m, RoundingMode.Unnecessary);
        act.Should().Throw<ArithmeticException>();
    }

    [Fact]
    public void results_over_96_bits_overflow_instead_of_rounding()
    {
        var big = new Money(70_000_000_000_000_000_000_000_000m, EUR);
        Action times = () => big.Times(1000m, RoundingMode.HalfUp);
        Action plus = () => big.Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big)
            .Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big).Plus(big);
        Action pad = () => _ = new Money(decimal.MaxValue, EUR);
        times.Should().Throw<OverflowException>();
        plus.Should().Throw<OverflowException>();
        pad.Should().Throw<OverflowException>();
    }

    [Fact]
    public void stripped_scale_ignores_trailing_zeros()
    {
        ExactDecimal.StrippedScale(10.100m).Should().Be(1);
        ExactDecimal.StrippedScale(0.000m).Should().Be(0);
        ExactDecimal.StrippedScale(10m).Should().Be(0);
        ExactDecimal.StrippedScale(0.0000001m).Should().Be(7);
    }

    [Fact]
    public void text_does_not_depend_on_the_current_culture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            new Money(10.1m, EUR).ToString().Should().Be("Money[amount=10.10, currency=EUR]");
            new Active(new DateOnly(2025, 1, 10)).ToString().Should().Be("Active[since=2025-01-10]");
            Action act = () => new Money(10.125m, EUR);
            act.Should().Throw<InvalidAmount>().WithMessage("Amount 10.125 has more than 2 decimals for EUR");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
