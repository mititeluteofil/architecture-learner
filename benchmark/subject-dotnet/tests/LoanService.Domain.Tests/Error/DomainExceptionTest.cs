using System.Reflection;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Error;

public class DomainExceptionTest
{
    [Fact]
    public void closed_with_exactly_four_subtypes()
    {
        var subtypes = typeof(DomainException).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(DomainException))).ToList();
        subtypes.Should().BeEquivalentTo([typeof(CurrencyMismatch), typeof(IllegalTransition), typeof(InvalidAmount), typeof(LoanNotFound)]);
        subtypes.Should().OnlyContain(t => t.IsSealed);
        typeof(DomainException).IsAbstract.Should().BeTrue();
        typeof(DomainException)
            .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Should().OnlyContain(c => !c.IsPublic && !c.IsFamily && !c.IsFamilyOrAssembly);
    }

    [Fact]
    public void stable_codes()
    {
        var eur = Currency.Of("EUR");
        var usd = Currency.Of("USD");
        new CurrencyMismatch(eur, usd).Code.Should().Be("currency-mismatch");
        new IllegalTransition("Draft", "Closed").Code.Should().Be("illegal-transition");
        new InvalidAmount("x").Code.Should().Be("invalid-amount");
        new LoanNotFound(Guid.NewGuid()).Code.Should().Be("loan-not-found");
    }

    [Fact]
    public void carry_data()
    {
        var t = new IllegalTransition("Draft", "Closed");
        t.From.Should().Be("Draft");
        t.To.Should().Be("Closed");
        t.Message.Should().Contain("Draft").And.Contain("Closed");
        t.Should().BeAssignableTo<Exception>();

        var id = Guid.NewGuid();
        new LoanNotFound(id).LoanId.Should().Be(id);
        var m = new CurrencyMismatch(Currency.Of("EUR"), Currency.Of("USD"));
        m.Expected.Code.Should().Be("EUR");
        m.Actual.Code.Should().Be("USD");
    }
}
