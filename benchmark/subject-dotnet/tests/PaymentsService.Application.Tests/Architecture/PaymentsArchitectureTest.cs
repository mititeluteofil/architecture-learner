using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace LoanServicing.PaymentsService.Application.Tests.Architecture;

/// <summary>The six ADR-0012 rules over payments-service, plus the context boundary of ADR-0022. Main assemblies only.</summary>
public class PaymentsArchitectureTest
{
    private const string Root = "LoanServicing.PaymentsService";
    private const string Domain = Root + ".Domain";
    private const string Application = Root + ".Application";
    private const string Adapter = Root + ".Adapter";
    private const string Persistence = Adapter + ".Persistence";

    private static readonly Assembly[] MainAssemblies = LoadMainAssemblies();

    private static Assembly[] LoadMainAssemblies()
    {
        var assemblies = Directory.GetFiles(AppContext.BaseDirectory, "PaymentsService.*.dll")
            .Where(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                return !name.EndsWith(".Tests") && !name.EndsWith(".Testing");
            })
            .Select(f => Assembly.LoadFrom(f))
            .ToArray();
        var names = assemblies.Select(a => a.GetName().Name).ToList();
        names.Should().Contain("PaymentsService.Domain");
        names.Should().Contain("PaymentsService.Application");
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
        // With no adapter slices the rule passes empty (allowEmptyShould(true) in Java).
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

    /// <summary>Microsoft.Extensions.Logging is the one allowed exception: the services log through ILogger.</summary>
    [Fact]
    public void no_frameworks_in_domain_or_application()
    {
        var types = Types.InAssemblies(MainAssemblies)
            .That().ResideInNamespaceStartingWith(Domain)
            .Or().ResideInNamespaceStartingWith(Application);
        AssertPasses(types.ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.Extensions.DependencyInjection",
                "Microsoft.Extensions.Configuration",
                "Microsoft.Extensions.Hosting",
                "Microsoft.Extensions.Options",
                "Microsoft.Extensions.Caching",
                "Microsoft.Extensions.Http",
                "Microsoft.Extensions.Primitives",
                "Microsoft.Extensions.FileProviders",
                "Microsoft.Extensions.Diagnostics")
            .GetResult());

        // And by assembly reference: of all Microsoft.Extensions assemblies only the logging abstractions.
        var referenced = MainAssemblies
            .Where(a => a.GetName().Name is "PaymentsService.Domain" or "PaymentsService.Application")
            .SelectMany(a => a.GetReferencedAssemblies())
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("Microsoft.Extensions", StringComparison.Ordinal))
            .Distinct();
        referenced.Should().OnlyContain(n => n == "Microsoft.Extensions.Logging.Abstractions");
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

    /// <summary>ADR-0022: the contexts talk over messages only; payments never links against loan code.</summary>
    [Fact]
    public void payments_never_depends_on_loan()
    {
        var types = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(Root);
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOn("LoanServicing.LoanService").GetResult());
    }
}
