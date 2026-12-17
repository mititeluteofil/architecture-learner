using System.Net;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NSubstitute;

namespace LoanServicing.LoanAdapterWeb.Tests;

public sealed class LoansControllerTests : IDisposable
{
    private const string Originate =
        "{\"borrowerId\":\"0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"},\n"
        + " \"annualInterestRatePercent\":\"12\",\"termMonths\":12,\"firstDueDate\":\"2030-02-01\"}\n";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    [Fact]
    public async Task originate_returns_201_with_location_and_sends_the_command()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(loan);

        HttpResponseMessage response = await _web.Post("/v1/loans", Originate, _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.GetValues("Location").Should().Equal("/v1/loans/" + loan.Id);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        json.GetProperty("state").GetString().Should().Be("DRAFT");
        json.GetProperty("principal").GetProperty("amount").GetString().Should().Be("1000.00");
        json.GetProperty("outstanding").GetProperty("currency").GetString().Should().Be("EUR");

        var command = WebTestSupport.Captured<IOriginateLoan.Command>(_web.OriginateLoan);
        command.Principal.Amount.Should().Be(1000.00m);
        command.Principal.Currency.CurrencyCode.Should().Be("EUR");
        command.Term.Months.Should().Be(12);
        command.Rate.AnnualPercent.Should().Be(12m);
        command.FirstDue.Should().Be(new DateOnly(2030, 2, 1));
    }

    [Fact]
    public async Task originate_without_idempotency_key_is_400()
    {
        HttpResponseMessage response = await _web.Post("/v1/loans", Originate);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("type").GetString().Should().Be("/problems/validation");
        json.GetProperty("code").GetString().Should().Be("validation");
        _web.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task replay_with_the_same_key_runs_the_use_case_once()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(loan);

        for (int i = 0; i < 2; i++)
        {
            HttpResponseMessage response = await _web.Post("/v1/loans", Originate, _web.Key);
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            response.Headers.GetValues("Location").Should().Equal("/v1/loans/" + loan.Id);
            (await WebTestSupport.Json(response)).GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        }

        _web.OriginateLoan.Received(1).Execute(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task same_key_with_a_different_body_is_422()
    {
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(WebTestSupport.DraftLoan());
        (await _web.Post("/v1/loans", Originate, _web.Key)).StatusCode.Should().Be(HttpStatusCode.Created);

        HttpResponseMessage response = await _web.Post("/v1/loans", Originate.Replace("1000.00", "999.00"), _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await WebTestSupport.Json(response)).GetProperty("type").GetString().Should().Be("/problems/idempotency-conflict");
        _web.OriginateLoan.Received(1).Execute(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task whitespace_in_the_body_does_not_change_the_hash()
    {
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(WebTestSupport.DraftLoan());
        (await _web.Post("/v1/loans", Originate, _web.Key)).StatusCode.Should().Be(HttpStatusCode.Created);

        HttpResponseMessage response = await _web.Post("/v1/loans", Originate.Replace("\n", string.Empty).Replace(" ", string.Empty), _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        _web.OriginateLoan.Received(1).Execute(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task get_returns_the_loan_and_the_schedule()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Returns(loan);

        HttpResponseMessage got = await _web.Get("/v1/loans/" + loan.Id);
        got.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await WebTestSupport.Json(got);
        json.GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        json.GetProperty("annualInterestRatePercent").GetString().Should().Be("12");
        json.GetProperty("termMonths").GetInt32().Should().Be(12);

        HttpResponseMessage schedule = await _web.Get("/v1/loans/" + loan.Id + "/schedule");
        schedule.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await WebTestSupport.Json(schedule);
        body.GetProperty("loanId").GetString().Should().Be(loan.Id.ToString());
        body.GetProperty("installments").GetArrayLength().Should().Be(12);
        var first = body.GetProperty("installments")[0];
        first.GetProperty("number").GetInt32().Should().Be(1);
        first.GetProperty("dueDate").GetString().Should().Be("2030-02-01");
        first.GetProperty("settled").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task activate_and_close_return_200()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Returns(loan);
        _web.CloseLoan.Execute(Arg.Any<ICloseLoan.Command>()).Returns(loan);

        (await _web.Post("/v1/loans/" + loan.Id + "/activation")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _web.Post("/v1/loans/" + loan.Id + "/closure")).StatusCode.Should().Be(HttpStatusCode.OK);

        WebTestSupport.Captured<IActivateLoan.Command>(_web.ActivateLoan).LoanId.Should().Be(loan.Id);
        _web.CloseLoan.Received(1).Execute(Arg.Any<ICloseLoan.Command>());
    }

    [Fact]
    public async Task the_same_key_on_another_loan_or_operation_is_not_a_replay()
    {
        Loan a = WebTestSupport.DraftLoan();
        Loan b = WebTestSupport.DraftLoan();
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Returns(a);
        _web.CloseLoan.Execute(Arg.Any<ICloseLoan.Command>()).Returns(a);

        (await _web.Post("/v1/loans/" + a.Id + "/activation", key: _web.Key)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _web.Post("/v1/loans/" + b.Id + "/activation", key: _web.Key)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _web.Post("/v1/loans/" + a.Id + "/closure", key: _web.Key)).StatusCode.Should().Be(HttpStatusCode.OK);

        _web.ActivateLoan.Received(2).Execute(Arg.Any<IActivateLoan.Command>());
        _web.CloseLoan.Received(1).Execute(Arg.Any<ICloseLoan.Command>());
    }
}
