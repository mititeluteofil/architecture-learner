using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>
/// ADR-0012 rules 2 to 5 over every payments assembly, plus the context boundary of ADR-0022 in both directions.
/// Loan-service's assemblies are in this project's output, which is what lets the reverse rule see them.
/// </summary>
public class PaymentsBootstrapArchitectureTest
{
    private const string Loan = "LoanServicing.LoanService";
    private const string Payments = "LoanServicing.PaymentsService";
    private const string PaymentsAdapter = Payments + ".Adapter";

    private static readonly Assembly[] MainAssemblies = LoadMainAssemblies();

    private static Assembly[] LoadMainAssemblies()
    {
        var assemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
            .Where(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                return (name.StartsWith("LoanService.", StringComparison.Ordinal) || name.StartsWith("PaymentsService.", StringComparison.Ordinal))
                    && !name.EndsWith(".Tests") && !name.EndsWith(".Testing");
            })
            .Select(f => Assembly.LoadFrom(f))
            .ToArray();
        var names = assemblies.Select(a => a.GetName().Name).ToList();
        names.Should().Contain([
            "PaymentsService.Domain", "PaymentsService.Application", "PaymentsService.Adapter.Web",
            "PaymentsService.Adapter.Persistence", "PaymentsService.Adapter.Messaging", "PaymentsService.Bootstrap",
            "LoanService.Domain", "LoanService.Bootstrap"]);
        return assemblies;
    }

    private static void AssertPasses(TestResult result) =>
        result.IsSuccessful.Should().BeTrue("offending types: {0}", string.Join(", ", result.FailingTypeNames ?? []));

    [Theory]
    [InlineData(Loan)]
    [InlineData(Payments)]
    public void application_does_not_depend_on_adapters(string root)
    {
        var types = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(root + ".Application");
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOn(root + ".Adapter").GetResult());
    }

    [Fact]
    public void payments_adapters_do_not_depend_on_each_other()
    {
        var prefix = PaymentsAdapter + ".";
        var slices = MainAssemblies.SelectMany(a => a.GetTypes())
            .Select(t => t.Namespace)
            .Where(ns => ns is not null && ns.StartsWith(prefix, StringComparison.Ordinal))
            .Select(ns => ns!.Substring(prefix.Length).Split('.')[0])
            .Distinct()
            .ToList();
        slices.Should().BeEquivalentTo(["Web", "Persistence", "Messaging"]);
        foreach (var slice in slices)
        {
            var others = slices.Where(o => o != slice).Select(o => prefix + o).ToArray();
            AssertPasses(Types.InAssemblies(MainAssemblies)
                .That().ResideInNamespaceStartingWith(prefix + slice)
                .ShouldNot().HaveDependencyOnAny(others)
                .GetResult());
        }
    }

    /// <summary>Microsoft.Extensions.Logging is the one allowed exception in payments: the services log through ILogger.</summary>
    [Fact]
    public void no_frameworks_in_payments_domain_or_application()
    {
        var types = Types.InAssemblies(MainAssemblies)
            .That().ResideInNamespaceStartingWith(Payments + ".Domain")
            .Or().ResideInNamespaceStartingWith(Payments + ".Application");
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
    }

    [Fact]
    public void only_payments_persistence_adapter_uses_database_libraries()
    {
        var types = Types.InAssemblies(MainAssemblies)
            .That().ResideInNamespaceStartingWith(Payments)
            .And().DoNotResideInNamespaceStartingWith(PaymentsAdapter + ".Persistence");
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOnAny("System.Data", "Npgsql").GetResult());
    }

    [Fact]
    public void payments_never_depends_on_loan()
    {
        var types = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(Payments);
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOn(Loan).GetResult());
    }

    [Fact]
    public void loan_never_depends_on_payments()
    {
        var types = Types.InAssemblies(MainAssemblies).That().ResideInNamespaceStartingWith(Loan);
        types.GetTypes().Should().NotBeEmpty();
        AssertPasses(types.ShouldNot().HaveDependencyOn(Payments).GetResult());
    }
}
