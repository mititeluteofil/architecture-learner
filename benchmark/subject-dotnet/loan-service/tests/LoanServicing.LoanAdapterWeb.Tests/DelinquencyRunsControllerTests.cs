using System.Net;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NSubstitute;

namespace LoanServicing.LoanAdapterWeb.Tests;

public sealed class DelinquencyRunsControllerTests : IDisposable
{
    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    [Fact]
    public async Task run_returns_202_and_sends_the_loan_id()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.EvaluateDelinquency.Execute(Arg.Any<IEvaluateDelinquency.Command>()).Returns(loan);

        HttpResponseMessage response = await _web.Post("/v1/delinquency-runs", "{\"loanId\":\"" + loan.Id + "\"}");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await WebTestSupport.Json(response)).GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        WebTestSupport.Captured<IEvaluateDelinquency.Command>(_web.EvaluateDelinquency).LoanId.Should().Be(loan.Id);
    }

    [Fact]
    public async Task replay_with_a_key_runs_once()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.EvaluateDelinquency.Execute(Arg.Any<IEvaluateDelinquency.Command>()).Returns(loan);

        for (int i = 0; i < 2; i++)
        {
            (await _web.Post("/v1/delinquency-runs", "{\"loanId\":\"" + loan.Id + "\"}", _web.Key)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        _web.EvaluateDelinquency.Received(1).Execute(Arg.Any<IEvaluateDelinquency.Command>());
    }

    [Fact]
    public async Task missing_loan_id_is_400()
    {
        HttpResponseMessage response = await _web.Post("/v1/delinquency-runs", "{}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WebTestSupport.Json(response)).GetProperty("type").GetString().Should().Be("/problems/validation");
    }
}
