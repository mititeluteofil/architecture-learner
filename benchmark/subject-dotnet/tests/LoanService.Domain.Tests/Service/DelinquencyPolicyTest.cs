using FluentAssertions;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Service;

public class DelinquencyPolicyTest
{
    [Fact]
    public void threshold()
    {
        DelinquencyPolicy.Standard().IsDelinquent(29).Should().BeFalse();
        DelinquencyPolicy.Standard().IsDelinquent(30).Should().BeTrue();
    }

    [Fact]
    public void positive_threshold()
    {
        var act = () => new DelinquencyPolicy(0);
        act.Should().Throw<ArgumentException>();
    }
}
