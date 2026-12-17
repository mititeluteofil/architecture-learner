using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Model;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

public sealed class PaymentsControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task payment_returns_200_with_the_application_and_passes_the_command()
    {
        var loan = TestLoans.Active();
        var paid = new Money(100.00m, TestLoans.Eur);
        var result = new PaymentApplication(new PaymentId(Guid.NewGuid()), paid, Money.Zero(TestLoans.Eur), []);
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(result);

        var response = await _host.Post($"/v1/loans/{loan.Id}/payments", "p1",
            """{"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}""");

        ((int)response.StatusCode).Should().Be(200);
        var json = await WebTestHost.Json(response);
        json["paymentId"]!.GetValue<string>().Should().Be(result.PaymentId.ToString());
        json["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");
        json["excess"]!["amount"]!.GetValue<string>().Should().Be("0.00");
        json["allocations"]!.AsArray().Should().BeEmpty();

        var command = (IApplyPayment.Command)_host.ApplyPayment.ReceivedCalls().Single().GetArguments()[0]!;
        command.LoanId.Should().Be(loan.Id);
        command.PaymentId.Should().NotBeNull();
        command.Amount.Should().Be(paid);
        command.On.Should().Be(new DateOnly(2026, 2, 1));
    }
}
