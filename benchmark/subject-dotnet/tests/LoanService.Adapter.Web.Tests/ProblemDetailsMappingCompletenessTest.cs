using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.CompilerServices;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

/// <summary>
/// Stands in for Java's compile-time check: the sealed switch over DomainException had no default, so a new
/// domain exception did not compile until it was mapped. C# cannot do that, so every concrete subclass must
/// map to a non-500 status here.
/// </summary>
public class ProblemDetailsMappingCompletenessTest
{
    [Fact]
    public void every_concrete_domain_exception_maps_to_a_non_500_problem()
    {
        var types = typeof(DomainException).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(DomainException)) && !t.IsAbstract)
            .ToList();
        types.Should().NotBeEmpty();

        foreach (var type in types)
        {
            // Skips constructors: only the type matters to the mapping.
            var exception = (DomainException)RuntimeHelpers.GetUninitializedObject(type);
            var context = new ExceptionContext(
                new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [])
            {
                Exception = exception,
            };

            new ProblemDetailsAdvice(NullLogger<ProblemDetailsAdvice>.Instance).OnException(context);

            context.ExceptionHandled.Should().BeTrue($"{type.Name} must be mapped");
            var result = context.Result.Should().BeOfType<ObjectResult>().Subject;
            result.StatusCode.Should().BeInRange(400, 499, $"{type.Name} must not map to a server error");
        }
    }
}
