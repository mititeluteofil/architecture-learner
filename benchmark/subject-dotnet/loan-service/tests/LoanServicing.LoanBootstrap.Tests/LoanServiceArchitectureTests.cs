using System.Reflection;
using FluentAssertions;
using LoanServicing.LoanAdapterMessaging;
using LoanServicing.LoanAdapterPersistence;
using LoanServicing.LoanAdapterWeb;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NetArchTest.Rules;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// The ADR-0012 rules over every project at once. The architecture test of LoanApplication cannot see the
/// adapters, because they are not referenced there.
/// </summary>
public class LoanServiceArchitectureTests
{
    private const string Domain = "LoanServicing.LoanDomain";
    private const string Application = "LoanServicing.LoanApplication";
    private const string Services = "LoanServicing.LoanApplication.Service";
    private const string WebAdapter = "LoanServicing.LoanAdapterWeb";
    private const string PersistenceAdapter = "LoanServicing.LoanAdapterPersistence";
    private const string MessagingAdapter = "LoanServicing.LoanAdapterMessaging";
    private const string Bootstrap = "LoanServicing.LoanBootstrap";

    private static readonly string[] AdapterNamespaces = [WebAdapter, PersistenceAdapter, MessagingAdapter];

    private static readonly string[] PortNamespaces = [Application + ".Port.In", Application + ".Port.Out"];

    private static readonly Assembly[] All =
    [
        typeof(Loan).Assembly,
        typeof(IOriginateLoan).Assembly,
        typeof(LoansController).Assembly,
        typeof(JdbcLoanRepository).Assembly,
        typeof(OutboxRelay).Assembly,
        typeof(LoanServiceApplication).Assembly,
    ];

    private static void Assert(TestResult result) =>
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));

    [Fact]
    public void domain_depends_only_on_system_and_itself()
    {
        Assert(Types.InAssemblies(All)
            .That().ResideInNamespaceStartingWith(Domain).And().DoNotHaveNameStartingWith("<")
            .Should().OnlyHaveDependenciesOn("System", Domain)
            .GetResult());
    }

    [Fact]
    public void application_does_not_depend_on_adapters()
    {
        Assert(Types.InAssemblies(All)
            .That().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny(AdapterNamespaces.Append(Bootstrap).ToArray())
            .GetResult());
    }

    [Fact]
    public void adapters_do_not_depend_on_each_other()
    {
        foreach (string adapter in AdapterNamespaces)
        {
            string[] others = AdapterNamespaces.Where(a => a != adapter).ToArray();
            Assert(Types.InAssemblies(All)
                .That().ResideInNamespaceStartingWith(adapter)
                .ShouldNot().HaveDependencyOnAny(others)
                .GetResult());
        }
    }

    [Fact]
    public void no_framework_in_domain_or_application()
    {
        Assert(Types.InAssemblies(All)
            .That().ResideInNamespaceStartingWith(Domain)
            .Or().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions")
            .GetResult());
    }

    [Fact]
    public void only_the_persistence_adapter_uses_npgsql()
    {
        Assert(Types.InAssemblies(All)
            .That().DoNotResideInNamespaceStartingWith(PersistenceAdapter)
            .ShouldNot().HaveDependencyOn("Npgsql")
            .GetResult());
    }

    [Fact]
    public void ports_are_interfaces()
    {
        foreach (string ns in PortNamespaces)
        {
            Assert(Types.InAssemblies(All)
                .That().ResideInNamespace(ns).And().AreNotNested()
                .Should().BeInterfaces()
                .GetResult());
        }
    }

    [Fact]
    public void web_adapter_does_not_use_the_services_directly()
    {
        Assert(Types.InAssemblies(All)
            .That().ResideInNamespaceStartingWith(WebAdapter)
            .Or().ResideInNamespaceStartingWith(PersistenceAdapter)
            .Or().ResideInNamespaceStartingWith(MessagingAdapter)
            .ShouldNot().HaveDependencyOn(Services)
            .GetResult());
    }

    [Fact]
    public void the_rules_look_at_types_of_all_six_projects()
    {
        // .NET only: a rule over zero types would pass without checking anything.
        foreach (string ns in new[] { Domain, Application, WebAdapter, PersistenceAdapter, MessagingAdapter, Bootstrap })
        {
            Types.InAssemblies(All).That().ResideInNamespaceStartingWith(ns).GetTypes().Should().NotBeEmpty(ns);
        }

        PortNamespaces
            .SelectMany(ns => Types.InAssemblies(All).That().ResideInNamespace(ns).And().AreNotNested().GetTypes())
            .Should().HaveCount(11);
    }

    [Fact]
    public void the_rules_can_fail()
    {
        // .NET only: the engine sees dependencies of the adapters and of the bootstrap, so the rules above are not blind.
        Types.InAssemblies(All).That().ResideInNamespaceStartingWith(WebAdapter)
            .ShouldNot().HaveDependencyOn(Application).GetResult().IsSuccessful.Should().BeFalse();
        Types.InAssemblies(All).That().ResideInNamespaceStartingWith(PersistenceAdapter)
            .ShouldNot().HaveDependencyOn("Npgsql").GetResult().IsSuccessful.Should().BeFalse();
        Types.InAssemblies(All).That().ResideInNamespaceStartingWith(Bootstrap)
            .ShouldNot().HaveDependencyOn(Services).GetResult().IsSuccessful.Should().BeFalse();
        Types.InAssemblies(All).That().ResideInNamespaceStartingWith(Domain)
            .ShouldNot().HaveDependencyOn("System").GetResult().IsSuccessful.Should().BeFalse();
    }
}
