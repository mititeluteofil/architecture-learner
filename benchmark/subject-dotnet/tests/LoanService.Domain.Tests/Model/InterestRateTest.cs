using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class InterestRateTest
{
    [Fact]
    public void accepts_the_bounds()
    {
        new InterestRate(0m).AnnualPercent.Should().Be(0m);
        new InterestRate(100m).AnnualPercent.Should().Be(100m);
    }

    [Fact]
    public void rejects_out_of_range()
    {
        var below = () => new InterestRate(-0.01m);
        below.Should().Throw<ArgumentOutOfRangeException>();
        var above = () => new InterestRate(100.01m);
        above.Should().Throw<ArgumentOutOfRangeException>();
        // decimal is a non-nullable value type: a null rate cannot be passed.
        typeof(InterestRate).GetConstructors().Single().GetParameters()[0].ParameterType.Should().Be(typeof(decimal));
    }

    [Fact]
    public void equality_is_scale_sensitive_like_big_decimal()
    {
        new InterestRate(5m).Should().Be(new InterestRate(5m));
        new InterestRate(5m).GetHashCode().Should().Be(new InterestRate(5m).GetHashCode());
        new InterestRate(5m).Should().NotBe(new InterestRate(5.00m));
    }
}
