using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using NetArchTest.Rules;

namespace LoanServicing.LoanService.Domain.Tests.Architecture;

/// <summary>Hexagonal layering: the domain depends on nothing but the BCL (ADR-0005).</summary>
public class LoanArchitectureTest
{
    private const string DomainNamespace = "LoanServicing.LoanService.Domain";

    private static readonly System.Reflection.Assembly DomainAssembly = typeof(Money).Assembly;

    [Fact]
    public void domain_assembly_references_only_the_base_class_library()
    {
        var referenced = DomainAssembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        referenced.Should().NotBeEmpty();
        referenced.Should().OnlyContain(n => n.StartsWith("System") || n == "netstandard" || n == "mscorlib",
            "the domain has no package or project references");
    }

    [Fact]
    public void domain_types_do_not_depend_on_frameworks_or_outer_layers()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Microsoft.Extensions",
                "Microsoft.EntityFrameworkCore",
                "System.Data",
                "Npgsql",
                "Dapper",
                "Confluent.Kafka",
                "LoanServicing.LoanService.Application",
                "LoanServicing.LoanService.Adapter")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void public_domain_types_live_under_the_domain_namespace()
    {
        DomainAssembly.GetExportedTypes()
            .Should().OnlyContain(t => t.Namespace != null && t.Namespace.StartsWith(DomainNamespace));
    }

    [Fact]
    public void value_objects_are_sealed_records_and_loan_is_a_sealed_class()
    {
        Type[] valueObjects =
            [typeof(Money), typeof(LoanId), typeof(BorrowerId), typeof(Draft), typeof(Active), typeof(Delinquent), typeof(PaidInFull), typeof(Closed)];
        foreach (var type in valueObjects)
        {
            type.IsSealed.Should().BeTrue($"{type.Name} is sealed");
            IsRecord(type).Should().BeTrue($"{type.Name} is a record");
        }

        typeof(Loan).IsSealed.Should().BeTrue();
        IsRecord(typeof(Loan)).Should().BeFalse("the aggregate is equal by id, not by value (ADR-0005)");
    }

    private static bool IsRecord(Type type) => type.GetMethod("<Clone>$") != null;
}
