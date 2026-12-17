using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

public sealed class DelinquencyRunsControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task run_returns_202_with_no_body_and_passes_the_loan_id()
    {
        var loan = TestLoans.Active();

        var response = await _host.Post("/v1/delinquency-runs", body: $$"""{"loanId":"{{loan.Id}}"}""");

        ((int)response.StatusCode).Should().Be(202);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
        _host.EvaluateDelinquency.Received(1).Handle(new IEvaluateDelinquency.Command(loan.Id));
    }

    [Fact]
    public async Task a_replay_with_the_same_key_does_not_run_again()
    {
        var loan = TestLoans.Active();
        var body = $$"""{"loanId":"{{loan.Id}}"}""";

        for (var i = 0; i < 2; i++)
        {
            var response = await _host.Post("/v1/delinquency-runs", "run-1", body);
            ((int)response.StatusCode).Should().Be(202);
        }

        _host.EvaluateDelinquency.Received(1).Handle(new IEvaluateDelinquency.Command(loan.Id));
    }
}
