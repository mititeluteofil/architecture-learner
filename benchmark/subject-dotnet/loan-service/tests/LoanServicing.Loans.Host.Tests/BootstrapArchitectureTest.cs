using System.Reflection;
using FluentAssertions;
using LoanServicing.Loans.Adapter.Messaging;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Adapter.Web;
using LoanServicing.Loans.Application.Port.In;
using NetArchTest.Rules;

namespace LoanServicing.Loans.Host.Tests;

/// <summary>
/// The adapter rules of ADR-0012 on the whole application. The application project's own architecture test can't see
/// the adapters from its references, so these are checked here, where every project is present.
/// </summary>
public sealed class BootstrapArchitectureTest
{
    private const string Web = "LoanServicing.Loans.Adapter.Web";
    private const string Persistence = "LoanServicing.Loans.Adapter.Persistence";
    private const string Messaging = "LoanServicing.Loans.Adapter.Messaging";
    private const string HostNamespace = "LoanServicing.Loans.Host";

    private static readonly Assembly ApplicationAssembly = typeof(IGetLoan).Assembly;
    private static readonly Assembly WebAssembly = typeof(LoanWebMapper).Assembly;
    private static readonly Assembly PersistenceAssembly = typeof(PgClient).Assembly;
    private static readonly Assembly MessagingAssembly = typeof(OutboxRelay).Assembly;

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
                     ApplicationAssembly, WebAssembly, MessagingAssembly, typeof(Program).Assembly,
                 })
        {
            AssertNoDependency(assembly, "Npgsql");
        }
    }

    /// <summary>Guards the rule above against passing vacuously: the adapter must actually be analysed.</summary>
    [Fact(DisplayName = "the persistence adapter is analysed")]
    public void Persistence_adapter_is_analysed()
    {
        var result = Types.InAssembly(PersistenceAssembly)
            .That().HaveName("PostgresLoanRepository")
            .Should().HaveDependencyOn("Npgsql")
            .GetResult();

        Types.InAssembly(PersistenceAssembly).That().HaveName("PostgresLoanRepository").GetTypes()
            .Should().NotBeEmpty();
        result.IsSuccessful.Should().BeTrue();
    }

    [Fact(DisplayName = "adapters do not depend on each other")]
    public void Adapters_do_not_depend_on_each_other()
    {
        AssertNoDependency(WebAssembly, Persistence, Messaging);
        AssertNoDependency(PersistenceAssembly, Web, Messaging, HostNamespace);
        AssertNoDependency(MessagingAssembly, Web, Persistence, HostNamespace);
    }

    [Fact(DisplayName = "application does not depend on adapters or the host")]
    public void Application_does_not_depend_on_adapters()
    {
        AssertNoDependency(ApplicationAssembly, "LoanServicing.Loans.Adapter", HostNamespace);
    }

    [Fact(DisplayName = "web adapter does not use the other adapters")]
    public void Web_adapter_does_not_use_the_other_adapters()
    {
        AssertNoDependency(WebAssembly, Persistence, Messaging);
    }
}
