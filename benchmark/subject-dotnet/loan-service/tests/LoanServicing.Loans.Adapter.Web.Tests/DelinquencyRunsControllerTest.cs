using System.Net;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LoanServicing.Loans.Adapter.Web.Tests;

public sealed class DelinquencyRunsControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task RunEvaluatesEveryLoanAndReturns202()
    {
        var a = LoanId.NewId();
        var b = LoanId.NewId();

        var response = await _host.Post("/v1/delinquency-runs", $$"""{"loanIds":["{{a}}","{{b}}"]}""");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await WebTestHost.ReadJson(response)).GetProperty("evaluated").GetInt32().Should().Be(2);
        _host.Evaluate.Received().Evaluate(new IEvaluateDelinquency.Command(a));
        _host.Evaluate.Received().Evaluate(new IEvaluateDelinquency.Command(b));
    }

    [Fact]
    public async Task ReplayWithSameKeyDoesNotEvaluateAgain()
    {
        var body = $$"""{"loanIds":["{{LoanId.NewId()}}"]}""";

        for (var i = 0; i < 2; i++)
        {
            var response = await _host.Post("/v1/delinquency-runs", body, "run-1");
            response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        _host.Evaluate.Received(1).Evaluate(Arg.Any<IEvaluateDelinquency.Command>());
    }

    [Fact]
    public async Task EmptyLoanListIsRejected()
    {
        var response = await _host.Post("/v1/delinquency-runs", """{"loanIds":[]}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WebTestHost.ReadJson(response)).GetProperty("type").GetString().Should().Be("/problems/validation");
    }

    [Fact]
    public async Task NonV7LoanIdIsRejected()
    {
        var response = await _host.Post("/v1/delinquency-runs", $$"""{"loanIds":["{{Guid.NewGuid()}}"]}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WebTestHost.ReadJson(response)).GetProperty("type").GetString().Should().Be("/problems/validation");
    }

    [Fact]
    public async Task UnknownLoanIs404()
    {
        _host.Evaluate.When(e => e.Evaluate(Arg.Any<IEvaluateDelinquency.Command>())).Throw(new LoanNotFound("x"));

        var response = await _host.Post("/v1/delinquency-runs", $$"""{"loanIds":["{{LoanId.NewId()}}"]}""");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WebTestHost.ReadJson(response)).GetProperty("type").GetString().Should()
            .Be("/problems/loan-not-found");
    }
}
