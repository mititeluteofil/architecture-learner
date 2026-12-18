using System.Net;
using FluentAssertions;
using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NSubstitute;

namespace LoanServicing.LoanAdapterWeb.Tests;

/// <summary>ADR-0019: a lost optimistic-lock race is HTTP 409 Problem Details, distinct from an illegal transition.</summary>
public sealed class ConcurrentModificationAdviceTests : IDisposable
{
    private const string Loan = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    [Fact]
    public async Task a_payment_that_loses_the_race_is_409()
    {
        _web.ApplyPayment.Execute(Arg.Any<IApplyPayment.Command>()).Returns(_ => throw new ConcurrentModification(new LoanId(Guid.Parse(Loan))));

        HttpResponseMessage response = await _web.Post(
            "/v1/loans/" + Loan + "/payments", "{\"amount\":{\"amount\":\"10.00\",\"currency\":\"EUR\"}}", Guid.NewGuid().ToString());

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        System.Text.Json.JsonElement problem = await WebTestSupport.Json(response);
        problem.GetProperty("type").GetString().Should().Be("/problems/concurrent-modification");
        problem.GetProperty("status").GetInt32().Should().Be(409);
        problem.GetProperty("code").GetString().Should().Be("concurrent-modification");
    }

    [Fact]
    public async Task a_delinquency_run_that_loses_the_race_is_409()
    {
        _web.EvaluateDelinquency.Execute(Arg.Any<IEvaluateDelinquency.Command>()).Returns(_ => throw new ConcurrentModification(new LoanId(Guid.Parse(Loan))));

        HttpResponseMessage response = await _web.Post("/v1/delinquency-runs", "{\"loanId\":\"" + Loan + "\"}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await WebTestSupport.Json(response)).GetProperty("code").GetString().Should().Be("concurrent-modification");
    }
}
