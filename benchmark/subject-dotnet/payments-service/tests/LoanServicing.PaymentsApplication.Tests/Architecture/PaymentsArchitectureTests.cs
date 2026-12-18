using System.Reflection;
using FluentAssertions;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using NetArchTest.Rules;

namespace LoanServicing.PaymentsApplication.Tests.Architecture;

/// <summary>The ADR-0012 rules that this module can see: it has the domain and the application layer, not the adapters.</summary>
public class PaymentsArchitectureTests
{
    private const string Domain = "LoanServicing.PaymentsDomain";
    private const string Application = "LoanServicing.PaymentsApplication";
    private const string PortIn = "LoanServicing.PaymentsApplication.Port.In";
    private const string PortOut = "LoanServicing.PaymentsApplication.Port.Out";

    private static readonly Assembly DomainAssembly = typeof(Payment).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(IReceivePayment).Assembly;
    private static readonly Assembly[] Both = [DomainAssembly, ApplicationAssembly];

    private static void Assert(TestResult result) =>
        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));

    [Fact]
    public void domain_depends_only_on_system_and_itself()
    {
        Assert(Types.InAssembly(DomainAssembly)
            .That().DoNotHaveNameStartingWith("<")
            .Should().OnlyHaveDependenciesOn("System", Domain)
            .GetResult());
    }

    [Fact]
    public void application_does_not_depend_on_adapters_or_bootstrap()
    {
        Assert(Types.InAssembly(ApplicationAssembly)
            .That().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny("LoanServicing.PaymentsAdapterWeb", "LoanServicing.PaymentsAdapterPersistence",
                "LoanServicing.PaymentsAdapterMessaging", "LoanServicing.PaymentsBootstrap")
            .GetResult());
    }

    [Fact]
    public void no_web_or_di_framework_in_domain_or_application()
    {
        // Logging abstractions are the slf4j counterpart and stay allowed; the web and DI frameworks do not.
        Assert(Types.InAssemblies(Both)
            .That().ResideInNamespaceStartingWith(Domain).Or().ResideInNamespaceStartingWith(Application)
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions.DependencyInjection",
                "Microsoft.Extensions.Hosting")
            .GetResult());
    }

    [Fact]
    public void ports_are_interfaces()
    {
        List<Type> ports = ApplicationAssembly.GetTypes()
            .Where(t => !t.IsNested && (t.Namespace == PortIn || t.Namespace == PortOut))
            .ToList();

        ports.Should().NotBeEmpty().And.OnlyContain(t => t.IsInterface,
            "ports are interfaces: " + string.Join(", ", ports.Where(t => !t.IsInterface)));
        ports.Should().HaveCount(17);
    }

    [Fact]
    public void payments_never_uses_loan_code()
    {
        Assert(Types.InAssemblies(Both)
            .That().ResideInNamespaceStartingWith("LoanServicing.Payments")
            .ShouldNot().HaveDependencyOnAny("LoanServicing.Loan")
            .GetResult());
    }
}
