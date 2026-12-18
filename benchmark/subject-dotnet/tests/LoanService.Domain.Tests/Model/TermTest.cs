using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class TermTest
{
    [Fact]
    public void accepts_the_bounds()
    {
        new Term(1).Months.Should().Be(1);
        new Term(360).Months.Should().Be(360);
    }

    [Fact]
    public void rejects_out_of_range()
    {
        foreach (var months in new[] { 0, -1, 361 })
        {
            var act = () => new Term(months);
            act.Should().Throw<ArgumentOutOfRangeException>();
        }
    }
}
