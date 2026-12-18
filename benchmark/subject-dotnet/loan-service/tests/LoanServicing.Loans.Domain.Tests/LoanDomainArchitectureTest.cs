using FluentAssertions;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;
using NetArchTest.Rules;

namespace LoanServicing.Loans.Domain.Tests;

public class LoanDomainArchitectureTest
{
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(Loan).Assembly;

    [Fact(DisplayName = "domain depends only on System and itself")]
    public void Domain_depends_only_on_the_framework_base()
    {
        // Microsoft.CodeAnalysis: compiler-embedded attributes (nullable annotations)
        var result = Types.InAssembly(DomainAssembly)
            .Should()
            .OnlyHaveDependenciesOn("System", "LoanServicing.Loans.Domain", "Microsoft.CodeAnalysis")
            .GetResult();
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Theory(DisplayName = "domain has no framework or infrastructure dependency")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Microsoft.Extensions")]
    [InlineData("Npgsql")]
    [InlineData("Confluent")]
    public void Domain_does_not_depend_on_infrastructure(string forbidden)
    {
        var result = Types.InAssembly(DomainAssembly).ShouldNot().HaveDependencyOn(forbidden).GetResult();
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact(DisplayName = "domain assembly references only System assemblies")]
    public void Domain_assembly_references_only_system()
    {
        DomainAssembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Should().OnlyContain(n => n.StartsWith("System", StringComparison.Ordinal) || n == "mscorlib");
    }

    [Fact(DisplayName = "DomainException subtypes are sealed")]
    public void Domain_exceptions_are_sealed()
    {
        var result = Types.InAssembly(DomainAssembly)
            .That().Inherit(typeof(DomainException))
            .Should().BeSealed()
            .GetResult();
        result.IsSuccessful.Should().BeTrue();
    }

    [Fact(DisplayName = "LoanState subtypes are sealed")]
    public void Loan_states_are_sealed()
    {
        var result = Types.InAssembly(DomainAssembly)
            .That().Inherit(typeof(LoanState))
            .Should().BeSealed()
            .GetResult();
        result.IsSuccessful.Should().BeTrue();
    }

    [Fact(DisplayName = "LoanEvent subtypes are sealed")]
    public void Loan_events_are_sealed()
    {
        var result = Types.InAssembly(DomainAssembly)
            .That().Inherit(typeof(LoanEvent))
            .Should().BeSealed()
            .GetResult();
        result.IsSuccessful.Should().BeTrue();
    }
}
