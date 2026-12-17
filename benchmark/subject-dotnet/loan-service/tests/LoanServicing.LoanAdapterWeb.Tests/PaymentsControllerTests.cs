using System.Net;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NSubstitute;

namespace LoanServicing.LoanAdapterWeb.Tests;

public sealed class PaymentsControllerTests : IDisposable
{
    private const string Body = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";

    private static readonly LoanId Loan = LoanId.NewId();
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    private static Money EurOf(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private void StubPayment() =>
        _web.ApplyPayment.Execute(Arg.Any<IApplyPayment.Command>()).Returns(call => new PaymentApplication(
            call.Arg<IApplyPayment.Command>().PaymentId,
            EurOf("400.00"),
            EurOf("0.00"),
            [new InstallmentAllocation(1, EurOf("10.00"), EurOf("83.33"))]));

    [Fact]
    public async Task payment_returns_200_and_sends_the_command()
    {
        StubPayment();

        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments", Body, _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("applied").GetProperty("amount").GetString().Should().Be("400.00");
        json.GetProperty("excess").GetProperty("amount").GetString().Should().Be("0.00");
        json.GetProperty("lines")[0].GetProperty("installmentNumber").GetInt32().Should().Be(1);
        json.GetProperty("lines")[0].GetProperty("principal").GetProperty("amount").GetString().Should().Be("83.33");

        var command = WebTestSupport.Captured<IApplyPayment.Command>(_web.ApplyPayment);
        command.LoanId.Should().Be(Loan);
        command.Amount.Should().Be(EurOf("400.00"));
        command.PaymentId.Should().NotBeNull();
    }

    [Fact]
    public async Task missing_key_is_400()
    {
        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments", Body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await WebTestSupport.Json(response)).GetProperty("code").GetString().Should().Be("validation");
        _web.ApplyPayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task replay_runs_the_use_case_once_and_returns_the_same_payment_id()
    {
        StubPayment();

        HttpResponseMessage firstResponse = await _web.Post($"/v1/loans/{Loan}/payments", Body, _web.Key);
        firstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        string first = await firstResponse.Content.ReadAsStringAsync();
        HttpResponseMessage secondResponse = await _web.Post($"/v1/loans/{Loan}/payments", Body, _web.Key);
        secondResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        string second = await secondResponse.Content.ReadAsStringAsync();

        second.Should().Be(first);
        _web.ApplyPayment.Received(1).Execute(Arg.Any<IApplyPayment.Command>());
    }

    [Fact]
    public async Task different_body_with_the_same_key_is_422()
    {
        StubPayment();
        (await _web.Post($"/v1/loans/{Loan}/payments", Body, _web.Key)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments", Body.Replace("400.00", "401.00"), _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("type").GetString().Should().Be("/problems/idempotency-conflict");
        json.GetProperty("code").GetString().Should().Be("idempotency-conflict");
        _web.ApplyPayment.Received(1).Execute(Arg.Any<IApplyPayment.Command>());
    }
}
