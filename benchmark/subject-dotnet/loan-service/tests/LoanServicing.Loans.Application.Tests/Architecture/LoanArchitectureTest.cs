using System.Reflection;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using NetArchTest.Rules;

namespace LoanServicing.Loans.Application.Tests.Architecture;

/// <summary>The six rules of ADR-0012. Adapter rules pass vacuously until adapters exist (P4/P5).</summary>
public class LoanArchitectureTest
{
    private const string Root = "LoanServicing.Loans";
    private const string Domain = Root + ".Domain";
    private const string Application = Root + ".Application";
    private const string Adapter = Root + ".Adapter";

    private static readonly Assembly[] Assemblies = [typeof(Loan).Assembly, typeof(IGetLoan).Assembly];

    private static Types AllTypes() => Types.InAssemblies(Assemblies);

    private static void AssertSuccess(TestResult result) =>
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));

    [Fact(DisplayName = "domain depends only on System and itself")]
    public void Domain_depends_only_on_dotnet_and_itself()
    {
        // Microsoft.CodeAnalysis: compiler-embedded attributes (nullable annotations)
        AssertSuccess(AllTypes()
            .That().ResideInNamespaceStartingWith(Domain)
            .Should().OnlyHaveDependenciesOn("System", Domain, "Microsoft.CodeAnalysis")
            .GetResult());
    }

    [Fact(DisplayName = "application does not depend on adapters")]
    public void Application_does_not_depend_on_adapters() =>
        AssertSuccess(AllTypes()
            .That().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOn(Adapter)
            .GetResult());

    [Fact(DisplayName = "adapter slices do not depend on each other")]
    public void Adapters_do_not_depend_on_each_other()
    {
        var prefix = Adapter + ".";
        var slices = AllTypes().GetTypes()
            .Select(t => t.Namespace)
            .Where(ns => ns is not null && ns.StartsWith(prefix, StringComparison.Ordinal))
            .Select(ns => ns!.Substring(prefix.Length).Split('.')[0])
            .Distinct()
            .ToList();
        foreach (var slice in slices)
        {
            var others = slices.Where(s => s != slice).Select(s => prefix + s).ToArray();
            if (others.Length == 0)
            {
                continue;
            }

            AssertSuccess(AllTypes()
                .That().ResideInNamespaceStartingWith(prefix + slice)
                .ShouldNot().HaveDependencyOnAny(others)
                .GetResult());
        }
    }

    [Fact(DisplayName = "no ASP.NET Core or Microsoft.Extensions in domain or application")]
    public void No_framework_in_domain_or_application() =>
        AssertSuccess(AllTypes()
            .That().ResideInNamespaceStartingWith(Domain).Or().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions")
            .GetResult());

    [Fact(DisplayName = "only the persistence adapter uses Npgsql or Dapper")]
    public void Only_persistence_adapter_uses_database_libraries() =>
        AssertSuccess(AllTypes()
            .That().DoNotResideInNamespaceStartingWith(Adapter + ".Persistence")
            .ShouldNot().HaveDependencyOnAny("Npgsql", "Dapper")
            .GetResult());

    [Fact(DisplayName = "top-level types in port packages are interfaces")]
    public void Ports_are_interfaces()
    {
        var ports = AllTypes()
            .That().ResideInNamespaceEndingWith(".Port.In").Or().ResideInNamespaceEndingWith(".Port.Out")
            .GetTypes()
            .Where(t => !t.IsNested)
            .ToList();
        ports.Should().NotBeEmpty();
        ports.Should().OnlyContain(t => t.IsInterface, "ports are interfaces");
    }
}
