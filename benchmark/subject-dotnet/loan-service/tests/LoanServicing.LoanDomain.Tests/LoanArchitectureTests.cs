using FluentAssertions;
using LoanServicing.LoanDomain.Model;
using NetArchTest.Rules;

namespace LoanServicing.LoanDomain.Tests;

/// <summary>Layering rules (ADR-0012 rule 1): the domain has no framework or infrastructure references.</summary>
public class LoanArchitectureTests
{
    [Fact]
    public void domain_depends_only_on_system_and_itself()
    {
        TestResult result = Types.InAssembly(typeof(Loan).Assembly)
            .That().DoNotHaveNameStartingWith("<")
            .Should().OnlyHaveDependenciesOn("System", "LoanServicing.LoanDomain")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void domain_assembly_references_only_the_base_class_library()
    {
        string[] references = typeof(Loan).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .ToArray();

        references.Should().OnlyContain(n => n == "System" || n.StartsWith("System.", StringComparison.Ordinal));
    }
}
