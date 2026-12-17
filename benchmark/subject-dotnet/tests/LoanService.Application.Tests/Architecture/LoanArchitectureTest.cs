using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace LoanServicing.LoanService.Application.Tests.Architecture;

/// <summary>
/// The six ADR-0012 rules over the main assemblies (no test assemblies). Adapters arrive in P4,
/// so rule 3 may match nothing yet.
/// </summary>
public class LoanArchitectureTest
{
    private const string Root = "LoanServicing.LoanService";
    private const string Domain = Root + ".Domain";
    private const string Application = Root + ".Application";
    private const string Adapter = Root + ".Adapter";
    private const string Persistence = Adapter + ".Persistence";

    private static readonly Assembly[] MainAssemblies = LoadMainAssemblies();

    private static Assembly[] LoadMainAssemblies()
    {
        var assemblies = Directory.GetFiles(AppContext.BaseDirectory, "LoanService.*.dll")
            .Where(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                return !name.EndsWith(".Tests") && !name.EndsWith(".Testing");
            })
            .Select(f => Assembly.LoadFrom(f))
            .ToArray();
        var names = assemblies.Select(a => a.GetName().Name).ToList();
        names.Should().Contain("LoanService.Domain");
        names.Should().Contain("LoanService.Application");
        return assemblies;
    }

    private static void AssertPasses(TestResult result) =>
        result.IsSuccessful.Should().BeTrue("offending types: {0}", string.Join(", ", result.FailingTypeNames ?? []));

    [Fact]
    public void domain_depends_only_on_system_and_itself()
    {
        var domainTypes = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(Domain);
        domainTypes.GetTypes().Should().NotBeEmpty();
        AssertPasses(domainTypes.Should().OnlyHaveDependenciesOn("System", Domain).GetResult());
    }

    [Fact]
    public void application_does_not_depend_on_adapters()
    {
        var types = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(Application);
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOn(Adapter).GetResult());
    }

    [Fact]
    public void adapters_do_not_depend_on_each_other()
    {
        // No adapters yet: with no slices the rule passes empty (allowEmptyShould(true) in Java).
        var prefix = Adapter + ".";
        var slices = MainAssemblies.SelectMany(a => a.GetTypes())
            .Select(t => t.Namespace)
            .Where(ns => ns is not null && ns.StartsWith(prefix, StringComparison.Ordinal))
            .Select(ns => ns!.Substring(prefix.Length).Split('.')[0])
            .Distinct()
            .ToList();
        foreach (var slice in slices)
        {
            var others = slices.Where(o => o != slice).Select(o => prefix + o).ToArray();
            if (others.Length == 0)
            {
                continue;
            }

            var result = Types.InAssemblies(MainAssemblies)
                .That().ResideInNamespaceStartingWith(prefix + slice)
                .ShouldNot().HaveDependencyOnAny(others)
                .GetResult();
            AssertPasses(result);
        }
    }

    [Fact]
    public void no_frameworks_in_domain_or_application()
    {
        var types = Types.InAssemblies(MainAssemblies)
            .That().ResideInNamespaceStartingWith(Domain)
            .Or().ResideInNamespaceStartingWith(Application);
        AssertPasses(types.ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions", "Microsoft.EntityFrameworkCore")
            .GetResult());
    }

    [Fact]
    public void only_persistence_adapter_uses_database_libraries()
    {
        var types = Types.InAssemblies(MainAssemblies).That().DoNotResideInNamespaceStartingWith(Persistence);
        AssertPasses(types.ShouldNot().HaveDependencyOnAny("System.Data", "Npgsql").GetResult());
    }

    [Fact]
    public void ports_are_interfaces_in_port_packages()
    {
        foreach (var ns in new[] { Application + ".Port.In", Application + ".Port.Out" })
        {
            var types = Types.InAssemblies(MainAssemblies)
                .That().ResideInNamespaceStartingWith(ns)
                .And().AreNotNested();
            types.GetTypes().Should().NotBeEmpty();
            AssertPasses(types.Should().BeInterfaces().GetResult());
        }
    }
}
