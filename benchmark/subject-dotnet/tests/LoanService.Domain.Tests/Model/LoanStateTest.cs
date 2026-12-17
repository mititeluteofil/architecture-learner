using System.Reflection;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanStateTest
{
    private static readonly DateOnly Day = new(2025, 1, 15);

    [Fact]
    public void permits_exactly_five_states()
    {
        var subtypes = typeof(LoanState).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(LoanState))).ToList();
        subtypes.Should().BeEquivalentTo([typeof(Draft), typeof(Active), typeof(Delinquent), typeof(PaidInFull), typeof(Closed)]);
        subtypes.Should().OnlyContain(t => t.IsSealed);
        typeof(LoanState).IsAbstract.Should().BeTrue();
        typeof(LoanState).GetConstructors(BindingFlags.Public | BindingFlags.Instance).Should().BeEmpty();
    }

    [Fact]
    public void state_name()
    {
        new Draft().StateName.Should().Be("Draft");
        new Delinquent(Day, 3).StateName.Should().Be("Delinquent");
    }

    [Fact]
    public void null_dates_rejected()
    {
        // DateOnly is a non-nullable value type, so a null date cannot be passed.
        typeof(Active).GetProperty(nameof(Active.Since))!.PropertyType.Should().Be(typeof(DateOnly));
        typeof(Delinquent).GetProperty(nameof(Delinquent.Since))!.PropertyType.Should().Be(typeof(DateOnly));
        typeof(PaidInFull).GetProperty(nameof(PaidInFull.On))!.PropertyType.Should().Be(typeof(DateOnly));
        typeof(Closed).GetProperty(nameof(Closed.On))!.PropertyType.Should().Be(typeof(DateOnly));
    }

    [Fact]
    public void days_past_due_positive()
    {
        var zero = () => new Delinquent(Day, 0);
        zero.Should().Throw<ArgumentException>();
        var negative = () => new Delinquent(Day, -5);
        negative.Should().Throw<ArgumentException>();
        new Delinquent(Day, 1).DaysPastDue.Should().Be(1);
    }
}
