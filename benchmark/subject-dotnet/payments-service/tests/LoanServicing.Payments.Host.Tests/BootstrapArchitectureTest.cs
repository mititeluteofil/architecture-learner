using System.Reflection;
using FluentAssertions;
using LoanServicing.Payments.Adapter.Messaging;
using LoanServicing.Payments.Adapter.Persistence;
using LoanServicing.Payments.Adapter.Web;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Model;
using NetArchTest.Rules;

namespace LoanServicing.Payments.Host.Tests;

/// <summary>
/// The adapter rules of ADR-0012 on the whole of payments-service. The application project's architecture test can't
/// see the adapters from its references, so they are checked here, where every project is present.
/// </summary>
public sealed class BootstrapArchitectureTest
{
    private const string Web = "LoanServicing.Payments.Adapter.Web";
    private const string Persistence = "LoanServicing.Payments.Adapter.Persistence";
    private const string Messaging = "LoanServicing.Payments.Adapter.Messaging";
    private const string HostNamespace = "LoanServicing.Payments.Host";

    private static readonly Assembly DomainAssembly = typeof(Payment).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(IGetPayment).Assembly;
    private static readonly Assembly WebAssembly = typeof(PaymentWebMapper).Assembly;
    private static readonly Assembly PersistenceAssembly = typeof(PgClient).Assembly;
    private static readonly Assembly MessagingAssembly = typeof(OutboxRelay).Assembly;
    private static readonly Assembly HostAssembly = typeof(PaymentsServiceApplication).Assembly;

    private static void AssertNoDependency(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        result.IsSuccessful.Should().BeTrue("offending types: {0}", string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact(DisplayName = "only the persistence adapter uses Npgsql")]
    public void Only_persistence_adapter_uses_npgsql()
    {
        foreach (var assembly in new[]
                 {
                     DomainAssembly, ApplicationAssembly, WebAssembly, MessagingAssembly, HostAssembly,
                 })
        {
            AssertNoDependency(assembly, "Npgsql");
        }
    }

    /// <summary>Guards the rule above against passing vacuously: the adapter must actually be analysed.</summary>
    [Fact(DisplayName = "the persistence adapter is analysed")]
    public void Persistence_adapter_is_analysed()
    {
        var types = Types.InAssembly(PersistenceAssembly).That().HaveName("PostgresSagaRepository");

        types.GetTypes().Should().NotBeEmpty();
        types.Should().HaveDependencyOn("Npgsql").GetResult().IsSuccessful.Should().BeTrue();
    }

    [Fact(DisplayName = "only the messaging adapter and the host use Kafka")]
    public void Only_messaging_adapter_uses_kafka()
    {
        foreach (var assembly in new[] { DomainAssembly, ApplicationAssembly, WebAssembly, PersistenceAssembly })
        {
            AssertNoDependency(assembly, "Confluent.Kafka");
        }
    }

    [Fact(DisplayName = "adapters do not depend on each other")]
    public void Adapters_do_not_depend_on_each_other()
    {
        AssertNoDependency(WebAssembly, Persistence, Messaging, HostNamespace);
        AssertNoDependency(PersistenceAssembly, Web, Messaging, HostNamespace);
        AssertNoDependency(MessagingAssembly, Web, Persistence, HostNamespace);
    }

    [Fact(DisplayName = "application does not depend on adapters or the host")]
    public void Application_does_not_depend_on_adapters()
    {
        AssertNoDependency(ApplicationAssembly, "LoanServicing.Payments.Adapter", HostNamespace);
    }

    [Fact(DisplayName = "web adapter does not use the other adapters")]
    public void Web_adapter_does_not_use_the_other_adapters()
    {
        AssertNoDependency(WebAssembly, Persistence, Messaging);
    }

    [Fact(DisplayName = "payments-service never touches loan-service code")]
    public void Payments_service_never_touches_loan_service_code()
    {
        foreach (var assembly in new[]
                 {
                     DomainAssembly, ApplicationAssembly, WebAssembly, PersistenceAssembly, MessagingAssembly,
                     HostAssembly,
                 })
        {
            AssertNoDependency(assembly, "LoanServicing.Loans");
        }
    }
}
