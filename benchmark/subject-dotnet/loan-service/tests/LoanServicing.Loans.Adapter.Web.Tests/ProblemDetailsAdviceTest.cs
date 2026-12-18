using System.Net;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static LoanServicing.Loans.Adapter.Web.Tests.WebTestHost;

namespace LoanServicing.Loans.Adapter.Web.Tests;

/// <summary>One test per row of the error mapping table (ADR-0014).</summary>
public sealed class ProblemDetailsAdviceTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static async Task AssertProblem(HttpResponseMessage response, string type, string? code = null)
    {
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be(type);
        if (code is not null)
        {
            body.GetProperty("code").GetString().Should().Be(code);
        }
    }

    [Fact]
    public async Task BeanValidationFailureIs400Validation()
    {
        var response = await _host.Post("/v1/loans", OriginateJson("not-a-number"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        await AssertProblem(response, "/problems/validation", "validation");
    }

    [Fact]
    public async Task MalformedUuidIs400Validation()
    {
        var response = await _host.Client.GetAsync("/v1/loans/not-a-uuid");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertProblem(response, "/problems/validation");
    }

    [Fact]
    public async Task NonV7UuidIs400Validation()
    {
        var response = await _host.Client.GetAsync("/v1/loans/" + Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertProblem(response, "/problems/validation");
    }

    [Fact]
    public async Task MissingIdempotencyKeyIs400Validation()
    {
        var response = await _host.Post("/v1/loans", OriginateJson("100.00"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertProblem(response, "/problems/validation");
    }

    [Fact]
    public async Task TermOutOfRangeIs400Validation()
    {
        var body = OriginateJson("100.00").Replace("\"termMonths\":3", "\"termMonths\":0");

        var response = await _host.Post("/v1/loans", body, "k");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertProblem(response, "/problems/validation");
    }

    [Fact]
    public async Task LoanNotFoundIs404()
    {
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Throws(new LoanNotFound("x"));

        var response = await _host.Client.GetAsync("/v1/loans/" + DraftLoan().Id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        await AssertProblem(response, "/problems/loan-not-found", "loan-not-found");
    }

    [Fact]
    public async Task IllegalTransitionIs409()
    {
        _host.Activate.When(a => a.Activate(Arg.Any<IActivateLoan.Command>()))
            .Throw(new IllegalTransition("Active", "Active"));

        var response = await _host.Post("/v1/loans/" + DraftLoan().Id + "/activation");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        await AssertProblem(response, "/problems/illegal-transition", "illegal-transition");
    }

    [Fact]
    public async Task CurrencyMismatchIs422()
    {
        _host.ApplyPayment.Apply(Arg.Any<IApplyPayment.Command>()).Throws(new CurrencyMismatch("EUR", "USD"));

        var response = await _host.Post("/v1/loans/" + DraftLoan().Id + "/payments", PaymentJson("10.00"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await AssertProblem(response, "/problems/unprocessable-amount", "currency-mismatch");
    }

    [Fact]
    public async Task InvalidAmountIs422()
    {
        _host.ApplyPayment.Apply(Arg.Any<IApplyPayment.Command>()).Throws(new InvalidAmount("too many decimals"));

        var response = await _host.Post("/v1/loans/" + DraftLoan().Id + "/payments", PaymentJson("10.00"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await AssertProblem(response, "/problems/unprocessable-amount", "invalid-amount");
    }

    [Fact]
    public async Task IdempotencyKeyReusedWithDifferentBodyIs422()
    {
        var loan = DraftLoan();
        _host.Originate.Originate(Arg.Any<IOriginateLoan.Command>()).Returns(loan.Id);
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var first = await _host.Post("/v1/loans", OriginateJson("100.00"), "same");
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await _host.Post("/v1/loans", OriginateJson("200.00"), "same");

        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await AssertProblem(second, "/problems/idempotency-conflict", "idempotency-conflict");
    }

    [Fact]
    public void EveryDomainErrorMapsToANon500Status()
    {
        // Replaces Java's compile-time exhaustiveness over the sealed DomainException hierarchy.
        var subtypes = typeof(DomainException).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false } && t.IsAssignableTo(typeof(DomainException)))
            .ToList();
        subtypes.Should().NotBeEmpty();

        foreach (var type in subtypes)
        {
            var exception = CreateInstance(type);
            var problem = ProblemDetailsExceptionHandler.Map(exception);
            problem.Should().NotBeNull($"{type.Name} must be mapped");
            problem!.Status.Should().NotBe(500, $"{type.Name} must not map to 500");
        }
    }

    private static DomainException CreateInstance(Type type)
    {
        var constructor = type.GetConstructors().Single();
        var args = constructor.GetParameters().Select(p => p.ParameterType == typeof(long) ? (object)1L : "x").ToArray();
        return (DomainException)constructor.Invoke(args);
    }
}
