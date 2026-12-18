using Xunit.Abstractions;
using Xunit.Sdk;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>Counterpart of JUnit's <c>@Order</c>; used with <see cref="OrderedByAttributeOrderer"/>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class OrderAttribute(int order) : Attribute
{
    public int Order { get; } = order;
}

/// <summary>Counterpart of <c>@TestMethodOrder(MethodOrderer.OrderAnnotation.class)</c>.</summary>
public sealed class OrderedByAttributeOrderer : ITestCaseOrderer
{
    public const string TypeName = "LoanServicing.PaymentsService.Bootstrap.Tests.OrderedByAttributeOrderer";
    public const string AssemblyName = "PaymentsService.Bootstrap.Tests";

    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
        where TTestCase : ITestCase =>
        testCases.OrderBy(t => t.TestMethod.Method
            .GetCustomAttributes(typeof(OrderAttribute).AssemblyQualifiedName)
            .Select(a => (int)a.GetConstructorArguments().First())
            .FirstOrDefault(int.MaxValue));
}
