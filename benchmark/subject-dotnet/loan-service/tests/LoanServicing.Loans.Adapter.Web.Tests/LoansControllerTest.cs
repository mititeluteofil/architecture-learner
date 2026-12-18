using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using NSubstitute;
using static LoanServicing.Loans.Adapter.Web.Tests.WebTestHost;

namespace LoanServicing.Loans.Adapter.Web.Tests;

public sealed class LoansControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task OriginateReturns201WithLocationAndMoneyAsString()
    {
        var loan = DraftLoan();
        _host.Originate.Originate(Arg.Any<IOriginateLoan.Command>()).Returns(loan.Id);
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var response = await _host.Post("/v1/loans", OriginateJson("1250.00"), "k1");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
        response.Headers.Location!.OriginalString.Should().Be("/v1/loans/" + loan.Id);
        var body = await ReadJson(response);
        body.GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        body.GetProperty("principal").GetProperty("amount").GetString().Should().Be("1250.00");
        body.GetProperty("principal").GetProperty("currency").GetString().Should().Be("EUR");
        body.GetProperty("state").GetString().Should().Be("DRAFT");
    }

    [Fact]
    public async Task ReplayWithSameKeyAndBodyReturnsStoredResponseWithoutRunningTheUseCaseAgain()
    {
        var loan = DraftLoan();
        _host.Originate.Originate(Arg.Any<IOriginateLoan.Command>()).Returns(loan.Id);
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);
        var body = OriginateJson("1250.00");

        for (var i = 0; i < 2; i++)
        {
            var response = await _host.Post("/v1/loans", body, "replay");
            response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);
            response.Headers.Location!.OriginalString.Should().Be("/v1/loans/" + loan.Id);
        }

        _host.Originate.Received(1).Originate(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task GetReturnsTheLoan()
    {
        var loan = DraftLoan();
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var response = await _host.Client.GetAsync("/v1/loans/" + loan.Id);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        var body = await ReadJson(response);
        body.GetProperty("outstandingBalance").GetProperty("amount").GetString().Should().Be("1250.00");
        body.GetProperty("termMonths").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task ScheduleReturnsInstallments()
    {
        var loan = DraftLoan();
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var response = await _host.Client.GetAsync("/v1/loans/" + loan.Id + "/schedule");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        var body = await ReadJson(response);
        body.GetProperty("loanId").GetString().Should().Be(loan.Id.ToString());
        body.GetProperty("installments").GetArrayLength().Should().Be(3);
        body.GetProperty("installments")[0].GetProperty("dueDate").GetString().Should().Be("2030-01-01");
    }

    [Fact]
    public async Task ActivationReturnsTheLoan()
    {
        var loan = DraftLoan();
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var response = await _host.Post("/v1/loans/" + loan.Id + "/activation");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (await ReadJson(response)).GetProperty("id").GetString().Should().Be(loan.Id.ToString());
        _host.Activate.Received().Activate(new IActivateLoan.Command(loan.Id));
    }

    [Fact]
    public async Task PaymentReturnsAllocation()
    {
        var loan = DraftLoan();
        var applied = new Money(100m, Eur);
        _host.ApplyPayment.Apply(Arg.Any<IApplyPayment.Command>()).Returns(
            new PaymentApplication(new PaymentId(Guid.NewGuid()), applied, Money.Zero(Eur), []));

        var response = await _host.Post("/v1/loans/" + loan.Id + "/payments", PaymentJson("100.00"), "pay-1");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        var body = await ReadJson(response);
        body.GetProperty("applied").GetProperty("amount").GetString().Should().Be("100.00");
        body.GetProperty("excess").GetProperty("amount").GetString().Should().Be("0.00");
    }

    [Fact]
    public async Task ClosureReturnsTheLoan()
    {
        var loan = DraftLoan();
        _host.GetLoan.Get(Arg.Any<IGetLoan.Query>()).Returns(loan);

        var response = await _host.Post("/v1/loans/" + loan.Id + "/closure");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        _host.Close.Received().Close(new ICloseLoan.Command(loan.Id));
    }
}
