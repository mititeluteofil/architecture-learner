using System.Reflection;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;

namespace LoanServicing.LoanDomain.Tests.Error;

public class DomainExceptionTests
{
    [Fact]
    public void codes_are_stable()
    {
        new CurrencyMismatch("x").Code.Should().Be("currency-mismatch");
        new InvalidAmount("x").Code.Should().Be("invalid-amount");
        new IllegalTransition("DRAFT", "CLOSED").Code.Should().Be("illegal-transition");
        new LoanNotFound("x").Code.Should().Be("loan-not-found");
    }

    [Fact]
    public void illegal_transition_exposes_from_and_to()
    {
        var e = new IllegalTransition("DRAFT", "CLOSED");
        e.From.Should().Be("DRAFT");
        e.To.Should().Be("CLOSED");
        e.Message.Should().Be("Cannot move loan from DRAFT to CLOSED");
    }

    [Fact]
    public void hierarchy_is_sealed_with_four_subtypes()
    {
        Type root = typeof(DomainException);
        root.IsAbstract.Should().BeTrue();
        ConstructorInfo[] constructors = root.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        constructors.Should().NotBeEmpty().And.OnlyContain(c => c.IsFamilyAndAssembly);

        Type[] subtypes = root.Assembly.GetTypes().Where(t => t.IsSubclassOf(root)).ToArray();
        subtypes.Should().HaveCount(4).And.OnlyContain(t => t.IsSealed);
    }
}
