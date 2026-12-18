using FluentAssertions;
using LoanServicing.Loans.Adapter.Web;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using NetArchTest.Rules;

namespace LoanServicing.Loans.Host.Tests;

/// <summary>Hexagonal layering across the whole service: the domain and application never see adapters or the host.</summary>
public class LoanServiceArchitectureTest
{
    private const string AspNetCore = "Microsoft.AspNetCore";
    private const string Web = "LoanServicing.Loans.Adapter.Web";
    private const string WebApi = "LoanServicing.Loans.Adapter.Web.Api";
    private const string HostNamespace = "LoanServicing.Loans.Host";

    private static readonly System.Reflection.Assembly Domain = typeof(Loan).Assembly;
    private static readonly System.Reflection.Assembly Application = typeof(IGetLoan).Assembly;
    private static readonly System.Reflection.Assembly WebAdapter = typeof(LoanWebMapper).Assembly;
    private static readonly System.Reflection.Assembly HostAssembly = typeof(Program).Assembly;

    private static void AssertNoDependency(System.Reflection.Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        result.IsSuccessful.Should().BeTrue("offending types: {0}",
            string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact(DisplayName = "domain does not depend on ASP.NET Core, adapters or the host")]
    public void Domain_does_not_depend_on_outer_layers() =>
        AssertNoDependency(Domain, AspNetCore, Web, HostNamespace);

    [Fact(DisplayName = "application does not depend on ASP.NET Core, adapters or the host")]
    public void Application_does_not_depend_on_outer_layers() =>
        AssertNoDependency(Application, AspNetCore, Web, HostNamespace);

    [Fact(DisplayName = "web adapter does not depend on the host")]
    public void Web_adapter_does_not_depend_on_the_host() => AssertNoDependency(WebAdapter, HostNamespace);

    [Fact(DisplayName = "generated DTOs are not used outside the web adapter (ADR-0013)")]
    public void Generated_dtos_stay_inside_the_web_adapter()
    {
        foreach (var assembly in new[] { Domain, Application, HostAssembly })
        {
            AssertNoDependency(assembly, WebApi);
        }

        var inWebAdapter = Types.InAssembly(WebAdapter)
            .That().DoNotResideInNamespaceStartingWith(Web)
            .GetTypes();
        inWebAdapter.Should().BeEmpty();
    }

    [Fact(DisplayName = "adapter slices do not depend on each other")]
    public void Adapter_slices_do_not_depend_on_each_other()
    {
        // The web adapter must not reach into the host's adapters, and the host adapters must not use web internals.
        AssertNoDependency(WebAdapter, HostNamespace + ".Adapter");
        var result = Types.InAssembly(HostAssembly)
            .That().ResideInNamespace(HostNamespace + ".Adapter")
            .ShouldNot().HaveDependencyOn(Web)
            .GetResult();
        result.IsSuccessful.Should().BeTrue();
    }
}
