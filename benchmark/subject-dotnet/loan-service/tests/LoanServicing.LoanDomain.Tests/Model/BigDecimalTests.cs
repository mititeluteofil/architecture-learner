using System.Numerics;
using FluentAssertions;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>.NET only: the 34-digit maths behind the schedule. Expected strings come from JDK 21 (DECIMAL128).</summary>
public class BigDecimalTests
{
    private static BigDecimal Of(string text)
    {
        int point = text.IndexOf('.', StringComparison.Ordinal);
        return point < 0
            ? new BigDecimal(BigInteger.Parse(text), 0)
            : new BigDecimal(BigInteger.Parse(text.Remove(point, 1)), text.Length - point - 1);
    }

    [Fact]
    public void divides_to_34_digits_half_even()
    {
        Of("5").Divide(Of("1200"), BigDecimal.Decimal128).ToString().Should().Be("0.004166666666666666666666666666666667");
        Of("2").Divide(Of("3"), BigDecimal.Decimal128).ToString().Should().Be("0.6666666666666666666666666666666667");
    }

    [Fact]
    public void exact_quotient_keeps_the_preferred_scale()
    {
        Of("12").Divide(Of("1200"), BigDecimal.Decimal128).ToString().Should().Be("0.01");
        Of("1.50").Divide(Of("0.5"), BigDecimal.Decimal128).ToString().Should().Be("3.0");
        Of("0").Divide(Of("3"), BigDecimal.Decimal128).ToString().Should().Be("0");
    }

    [Fact]
    public void pow_follows_the_jdk_algorithm()
    {
        BigDecimal monthly = Of("5").Divide(Of("1200"), BigDecimal.Decimal128);
        BigDecimal.One.Add(monthly).Pow(360, BigDecimal.Decimal128).ToString().Should().Be("4.467744314006132212428070110413016");
        Of("1.0041666666666666666666666666666667").Pow(360, BigDecimal.Decimal128).ToString()
            .Should().Be("4.467744314006132212428070110413069");
    }

    [Fact]
    public void add_subtract_multiply_are_exact()
    {
        Of("0.1").Add(Of("0.22")).ToString().Should().Be("0.32");
        Of("1").Subtract(Of("1.5")).ToString().Should().Be("-0.5");
        Of("1.25").Multiply(Of("0.04")).ToString().Should().Be("0.0500");
    }

    [Fact]
    public void set_scale_rounds_with_the_given_mode()
    {
        Of("0.105").SetScale(2, RoundingMode.HalfEven).ToString().Should().Be("0.10");
        Of("0.115").SetScale(2, RoundingMode.HalfEven).ToString().Should().Be("0.12");
        Of("0.105").SetScale(2, RoundingMode.HalfUp).ToString().Should().Be("0.11");
        Of("-0.105").SetScale(2, RoundingMode.HalfEven).ToString().Should().Be("-0.10");
    }

    [Fact]
    public void compares_by_value_and_not_by_scale()
    {
        Of("1.0").Should().Be(Of("1"));
        Of("1.0").GetHashCode().Should().Be(Of("1").GetHashCode());
        Of("1.01").CompareTo(Of("1.1")).Should().BeNegative();
        Of("2").Max(Of("3")).ToString().Should().Be("3");
    }

    [Fact]
    public void converts_to_decimal_and_back()
    {
        BigDecimal.FromDecimal(12.50m).ToString().Should().Be("12.50");
        Of("12.50").ToDecimal().Should().Be(12.50m);
        Of("12.50").ToDecimal().Scale.Should().Be(2);
    }
}
