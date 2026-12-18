using System.Reflection;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NetArchTest.Rules;

namespace LoanServicing.LoanApplication.Tests.Architecture;

/// <summary>The six rules of ADR-0012, plus "ports have no default methods" (ADR-0010).</summary>
public class LoanArchitectureTests
{
    private const string Domain = "LoanServicing.LoanDomain";
    private const string Application = "LoanServicing.LoanApplication";
    private const string PortIn = "LoanServicing.LoanApplication.Port.In";
    private const string PortOut = "LoanServicing.LoanApplication.Port.Out";

    private static readonly string[] AdapterNamespaces =
    [
        "LoanServicing.LoanAdapterWeb",
        "LoanServicing.LoanAdapterPersistence",
        "LoanServicing.LoanAdapterMessaging",
    ];

    private static readonly Assembly DomainAssembly = typeof(Loan).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(IOriginateLoan).Assembly;

    private static readonly Assembly[] Both = [DomainAssembly, ApplicationAssembly];

    private static void Assert(TestResult result) =>
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));

    /// <summary>Top-level types of the two port namespaces. Nested command records are not ports themselves.</summary>
    private static List<Type> Ports() => ApplicationAssembly.GetTypes()
        .Where(t => !t.IsNested && (t.Namespace == PortIn || t.Namespace == PortOut))
        .ToList();

    [Fact]
    public void domain_depends_only_on_system_and_itself()
    {
        Assert(Types.InAssembly(DomainAssembly)
            .That().DoNotHaveNameStartingWith("<")
            .Should().OnlyHaveDependenciesOn("System", Domain)
            .GetResult());
    }

    [Fact]
    public void application_does_not_depend_on_adapters()
    {
        Assert(Types.InAssembly(ApplicationAssembly)
            .That().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny(AdapterNamespaces)
            .GetResult());
    }

    [Fact]
    public void adapters_do_not_depend_on_each_other()
    {
        // No adapter exists yet (P4 and P5 add them), so every slice is empty and the rule holds trivially, as in Java.
        foreach (string adapter in AdapterNamespaces)
        {
            string[] others = AdapterNamespaces.Where(a => a != adapter).ToArray();
            Assert(Types.InAssemblies(Both)
                .That().ResideInNamespaceStartingWith(adapter)
                .ShouldNot().HaveDependencyOnAny(others)
                .GetResult());
        }
    }

    [Fact]
    public void no_framework_in_domain_or_application()
    {
        Assert(Types.InAssemblies(Both)
            .That().ResideInNamespaceStartingWith(Domain)
            .Or().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions")
            .GetResult());
    }

    [Fact]
    public void only_the_persistence_adapter_uses_npgsql()
    {
        Assert(Types.InAssemblies(Both)
            .That().DoNotResideInNamespaceStartingWith("LoanServicing.LoanAdapterPersistence")
            .ShouldNot().HaveDependencyOn("Npgsql")
            .GetResult());
    }

    [Fact]
    public void ports_are_interfaces()
    {
        Ports().Should().NotBeEmpty().And.OnlyContain(t => t.IsInterface, "ports are interfaces: " + string.Join(", ", Ports().Where(t => !t.IsInterface)));
    }

    [Fact]
    public void ports_live_in_port_namespaces()
    {
        Assert(Types.InAssemblies(Both)
            .That().HaveNameEndingWith("Repository").Or().HaveNameEndingWith("Publisher")
            .And().ResideInNamespaceStartingWith(Application).And().AreInterfaces()
            .Should().ResideInNamespace(PortOut)
            .Or().ResideInNamespace(PortIn)
            .GetResult());
    }

    [Fact]
    public void ports_have_no_default_methods()
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        List<string> defaults = ApplicationAssembly.GetTypes()
            .Where(t => t.IsInterface && (t.Namespace == PortIn || t.Namespace == PortOut))
            .SelectMany(t => t.GetMethods(All))
            .Where(m => !m.IsAbstract)
            .Select(m => m.DeclaringType!.Name + "." + m.Name + " is a default method")
            .ToList();

        defaults.Should().BeEmpty();
    }

    [Fact]
    public void the_port_rules_cover_all_fourteen_ports()
    {
        // .NET only: a rule over zero types would pass without checking anything.
        Ports().Select(t => t.Name).Order(StringComparer.Ordinal).Should().Equal(
            "IActivateLoan", "IApplyPayment", "ICloseLoan", "IEvaluateDelinquency", "IExchangeRates",
            "IGetLoan", "IHandleApplyPaymentCommand", "IIdempotencyStore", "IInbox", "ILoanEventPublisher", "ILoanReplyPublisher",
            "ILoanRepository", "IOriginateLoan", "IOutboxStore");
    }
}
