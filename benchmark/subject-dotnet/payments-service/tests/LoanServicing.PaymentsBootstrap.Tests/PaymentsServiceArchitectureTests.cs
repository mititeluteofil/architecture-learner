using System.Reflection;
using FluentAssertions;
using LoanServicing.PaymentsAdapterMessaging;
using LoanServicing.PaymentsAdapterPersistence;
using LoanServicing.PaymentsAdapterWeb;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using NetArchTest.Rules;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>
/// The ADR-0012 rules over every payments project at once, plus ADR-0022: payments-service never depends on loan code,
/// so the only coupling between the two services is the contracts.
/// </summary>
public class PaymentsServiceArchitectureTests
{
    private const string Domain = "LoanServicing.PaymentsDomain";
    private const string Application = "LoanServicing.PaymentsApplication";
    private const string Services = "LoanServicing.PaymentsApplication.Service";
    private const string WebAdapter = "LoanServicing.PaymentsAdapterWeb";
    private const string PersistenceAdapter = "LoanServicing.PaymentsAdapterPersistence";
    private const string MessagingAdapter = "LoanServicing.PaymentsAdapterMessaging";
    private const string Bootstrap = "LoanServicing.PaymentsBootstrap";

    private static readonly string[] AdapterNamespaces = [WebAdapter, PersistenceAdapter, MessagingAdapter];

    private static readonly Assembly[] All =
    [
        typeof(Payment).Assembly,
        typeof(IReceivePayment).Assembly,
        typeof(PaymentsController).Assembly,
        typeof(JdbcPaymentRepository).Assembly,
        typeof(OutboxRelay).Assembly,
        typeof(PaymentsServiceApplication).Assembly,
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
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.Extensions.DependencyInjection", "Microsoft.Extensions.Hosting")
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
    public void only_the_messaging_adapter_uses_kafka()
    {
        Assert(Types.InAssemblies(All)
            .That().DoNotResideInNamespaceStartingWith(MessagingAdapter)
            .ShouldNot().HaveDependencyOn("Confluent.Kafka")
            .GetResult());
    }

    [Fact]
    public void ports_are_interfaces()
    {
        foreach (string ns in new[] { Application + ".Port.In", Application + ".Port.Out" })
        {
            var ports = Types.InAssemblies(All).That().ResideInNamespace(ns).And().AreNotNested();
            ports.GetTypes().Should().NotBeEmpty(ns);
            Assert(ports.Should().BeInterfaces().GetResult());
        }
    }

    [Fact]
    public void adapters_do_not_use_the_services_directly()
    {
        Assert(Types.InAssemblies(All)
            .That().ResideInNamespaceStartingWith(WebAdapter)
            .Or().ResideInNamespaceStartingWith(PersistenceAdapter)
            .Or().ResideInNamespaceStartingWith(MessagingAdapter)
            .ShouldNot().HaveDependencyOn(Services)
            .GetResult());
    }

    [Fact]
    public void payments_never_uses_loan_code()
    {
        // "LoanServicing.Loan" is the namespace prefix of every loan-service project; the payments ones start with "LoanServicing.Payments".
        var payments = Types.InAssemblies(All).That().ResideInNamespaceStartingWith("LoanServicing.Payments");
        payments.GetTypes().Should().NotBeEmpty();
        Assert(payments.ShouldNot().HaveDependencyOnAny("LoanServicing.Loan").GetResult());
    }
}
