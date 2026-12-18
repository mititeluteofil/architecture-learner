using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

public sealed class LoansControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task originate_returns_201_with_location_and_passes_the_command()
    {
        var loan = TestLoans.Draft();
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(loan);

        var response = await _host.Post("/v1/loans", "k1", TestLoans.OriginateBody());

        ((int)response.StatusCode).Should().Be(201);
        response.Headers.Location!.ToString().Should().Be($"http://localhost/v1/loans/{loan.Id}");
        var json = await WebTestHost.Json(response);
        json["id"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        json["state"]!.GetValue<string>().Should().Be("DRAFT");
        json["principal"]!["amount"]!.GetValue<string>().Should().Be("1200.00");
        json["principal"]!["currency"]!.GetValue<string>().Should().Be("EUR");
        json["termMonths"]!.GetValue<int>().Should().Be(12);

        var command = (IOriginateLoan.Command)_host.OriginateLoan.ReceivedCalls().Single().GetArguments()[0]!;
        command.Borrower.Value.Should().Be(TestLoans.Borrower);
        command.Principal.Amount.Should().Be(1200.00m);
        command.Principal.Currency.Should().Be(TestLoans.Eur);
        command.Rate.AnnualPercent.Should().Be(6m);
        command.Term.Months.Should().Be(12);
        command.FirstDue.Should().Be(new DateOnly(2026, 2, 1));
    }

    [Fact]
    public async Task get_returns_200_and_passes_the_loan_id()
    {
        var loan = TestLoans.Active();
        _host.GetLoan.Handle(Arg.Any<IGetLoan.Command>()).Returns(loan);

        var response = await _host.Get($"/v1/loans/{loan.Id}");

        ((int)response.StatusCode).Should().Be(200);
        var json = await WebTestHost.Json(response);
        json["id"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        json["state"]!.GetValue<string>().Should().Be("ACTIVE");
        json["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1200.00");
        _host.GetLoan.Received(1).Handle(new IGetLoan.Command(loan.Id));
    }

    [Fact]
    public async Task schedule_returns_the_installments()
    {
        var loan = TestLoans.Active();
        _host.GetLoan.Handle(Arg.Any<IGetLoan.Command>()).Returns(loan);

        var response = await _host.Get($"/v1/loans/{loan.Id}/schedule");

        ((int)response.StatusCode).Should().Be(200);
        var json = await WebTestHost.Json(response);
        json["loanId"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        json["installments"]!.AsArray().Should().HaveCount(12);
        json["installments"]![0]!["number"]!.GetValue<int>().Should().Be(1);
        json["installments"]![0]!["dueDate"]!.GetValue<string>().Should().Be("2026-02-01");
        json["installments"]![0]!["settled"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task activate_returns_200_and_passes_the_loan_id()
    {
        var loan = TestLoans.Active();
        _host.ActivateLoan.Handle(Arg.Any<IActivateLoan.Command>()).Returns(loan);

        var response = await _host.Post($"/v1/loans/{loan.Id}/activation");

        ((int)response.StatusCode).Should().Be(200);
        (await WebTestHost.Json(response))["state"]!.GetValue<string>().Should().Be("ACTIVE");
        _host.ActivateLoan.Received(1).Handle(new IActivateLoan.Command(loan.Id));
    }

    [Fact]
    public async Task close_returns_200_and_passes_the_loan_id()
    {
        var loan = TestLoans.Active();
        _host.CloseLoan.Handle(Arg.Any<ICloseLoan.Command>()).Returns(loan);

        var response = await _host.Post($"/v1/loans/{loan.Id}/closure", "close-1");

        ((int)response.StatusCode).Should().Be(200);
        (await WebTestHost.Json(response))["id"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        _host.CloseLoan.Received(1).Handle(new ICloseLoan.Command(loan.Id));
    }
}
