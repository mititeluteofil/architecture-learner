using FluentAssertions;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using NSubstitute;

namespace LoanServicing.PaymentsService.Adapter.Web.Tests;

public sealed class PaymentsControllerTest : IDisposable
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Guid Loan = Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1");
    private static readonly string Body =
        $$"""{"loanId":"{{Loan}}","amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-03-01"}""";

    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static Money EurOf(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static IGetPayment.PaymentView View(SagaState state) =>
        new(Guid.NewGuid(), Loan, EurOf("100.00"), new DateOnly(2026, 3, 1), state);

    private static SagaState Awaiting() =>
        new SagaState.AwaitingLoan(Guid.NewGuid(), 1, DateTimeOffset.Parse("2026-03-01T10:05:00Z"));

    private Task<HttpResponseMessage> Submit(string? key, string body) => _host.Post("/v1/payments", key, body);

    private static async Task AssertProblem(HttpResponseMessage response, int status, string type, string code)
    {
        ((int)response.StatusCode).Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestHost.Json(response);
        json["type"]!.GetValue<string>().Should().Be("/problems/" + type);
        json["code"]!.GetValue<string>().Should().Be(code);
        json["status"]!.GetValue<int>().Should().Be(status);
    }

    [Fact]
    public async Task a_payment_is_accepted_202_with_location_and_its_status()
    {
        var view = View(Awaiting());
        _host.ReceivePayment.Handle(Arg.Any<IReceivePayment.Command>()).Returns(view);

        var response = await Submit(Guid.NewGuid().ToString(), Body);

        ((int)response.StatusCode).Should().Be(202);
        response.Headers.Location!.ToString().Should().Be($"http://localhost/v1/payments/{view.PaymentId}");
        var json = await WebTestHost.Json(response);
        json["paymentId"]!.GetValue<string>().Should().Be(view.PaymentId.ToString());
        json["loanId"]!.GetValue<string>().Should().Be(Loan.ToString());
        json["amount"]!["amount"]!.GetValue<string>().Should().Be("100.00");
        json["status"]!.GetValue<string>().Should().Be("AWAITING_LOAN");

        var command = _host.ReceivePayment.ReceivedCalls().Single().GetArguments()[0].Should()
            .BeOfType<IReceivePayment.Command>().Subject;
        command.LoanId.Should().Be(Loan);
        command.Amount.Should().Be(EurOf("100.00"));
        command.ReceivedOn.Should().Be(new DateOnly(2026, 3, 1));
    }

    [Fact]
    public async Task a_replay_with_the_same_key_answers_the_same_and_starts_one_saga()
    {
        _host.ReceivePayment.Handle(Arg.Any<IReceivePayment.Command>()).Returns(_ => View(Awaiting()));
        var key = Guid.NewGuid().ToString();

        var first = await Submit(key, Body);
        var second = await Submit(key, Body);

        ((int)first.StatusCode).Should().Be(202);
        ((int)second.StatusCode).Should().Be(202);
        (await second.Content.ReadAsStringAsync()).Should().Be(await first.Content.ReadAsStringAsync());
        _host.ReceivePayment.Received(1).Handle(Arg.Any<IReceivePayment.Command>());
    }

    [Fact]
    public async Task the_same_key_with_another_body_is_422_idempotency_conflict()
    {
        _host.ReceivePayment.Handle(Arg.Any<IReceivePayment.Command>()).Returns(_ => View(Awaiting()));
        var key = Guid.NewGuid().ToString();
        ((int)(await Submit(key, Body)).StatusCode).Should().Be(202);

        await AssertProblem(
            await Submit(key, Body.Replace("100.00", "200.00")), 422, "idempotency-conflict", "idempotency-conflict");
        _host.ReceivePayment.Received(1).Handle(Arg.Any<IReceivePayment.Command>());
    }

    [Fact]
    public async Task a_failed_request_is_not_stored_so_the_key_can_be_retried()
    {
        var calls = 0;
        _host.ReceivePayment.Handle(Arg.Any<IReceivePayment.Command>()).Returns(_ =>
            calls++ == 0 ? throw new InvalidPayment("nope") : View(Awaiting()));
        var key = Guid.NewGuid().ToString();

        ((int)(await Submit(key, Body)).StatusCode).Should().Be(422);
        ((int)(await Submit(key, Body)).StatusCode).Should().Be(202);
    }

    [Fact]
    public async Task a_missing_idempotency_key_is_400()
    {
        await AssertProblem(await Submit(null, Body), 400, "validation", "validation");
        _host.ReceivePayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_malformed_amount_is_400()
    {
        await AssertProblem(await Submit("k", Body.Replace("100.00", "abc")), 400, "validation", "validation");
        _host.ReceivePayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_numeric_amount_is_rejected_not_coerced_to_a_string()
    {
        await AssertProblem(await Submit("k", Body.Replace("\"100.00\"", "100.00")), 400, "validation", "validation");
        _host.ReceivePayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_missing_loan_id_is_400()
    {
        await AssertProblem(
            await Submit("k", Body.Replace($"\"loanId\":\"{Loan}\",", "")), 400, "validation", "validation");
    }

    [Fact]
    public async Task unreadable_json_is_400()
    {
        await AssertProblem(await Submit("k", "{not json"), 400, "validation", "validation");
    }

    [Fact]
    public async Task an_unknown_currency_is_400()
    {
        await AssertProblem(await Submit("k", Body.Replace("EUR", "ZZZ")), 400, "validation", "validation");
    }

    [Fact]
    public async Task too_many_decimals_are_422()
    {
        await AssertProblem(await Submit("k", Body.Replace("100.00", "100.001")), 422, "invalid-amount", "invalid-amount");
        _host.ReceivePayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_payment_the_domain_refuses_is_422()
    {
        _host.ReceivePayment.Handle(Arg.Any<IReceivePayment.Command>())
            .Returns(_ => throw new InvalidPayment("Payment must be positive"));

        await AssertProblem(await Submit("k", Body), 422, "invalid-amount", "invalid-amount");
    }

    [Fact]
    public async Task get_shows_a_completed_payment_with_its_refund()
    {
        var view = View(new SagaState.Completed(EurOf("80.00"), EurOf("20.00")));
        _host.GetPayment.Handle(new IGetPayment.Query(view.PaymentId)).Returns(view);

        var response = await _host.Get($"/v1/payments/{view.PaymentId}");

        ((int)response.StatusCode).Should().Be(200);
        var json = await WebTestHost.Json(response);
        json["status"]!.GetValue<string>().Should().Be("COMPLETED");
        json["applied"]!["amount"]!.GetValue<string>().Should().Be("80.00");
        json["refunded"]!["amount"]!.GetValue<string>().Should().Be("20.00");
    }

    [Fact]
    public async Task get_shows_a_refunded_payment_with_the_reason()
    {
        var view = View(new SagaState.Refunded(EurOf("100.00"), RejectionReason.LOAN_CLOSED));
        _host.GetPayment.Handle(Arg.Any<IGetPayment.Query>()).Returns(view);

        var json = await WebTestHost.Json(await _host.Get($"/v1/payments/{view.PaymentId}"));

        json["status"]!.GetValue<string>().Should().Be("REFUNDED");
        json["reason"]!.GetValue<string>().Should().Be("LOAN_CLOSED");
        json["refunded"]!["amount"]!.GetValue<string>().Should().Be("100.00");
    }

    [Fact]
    public async Task an_unknown_payment_is_404()
    {
        var id = Guid.NewGuid();
        _host.GetPayment.Handle(Arg.Any<IGetPayment.Query>()).Returns(_ => throw new PaymentNotFound(id));

        await AssertProblem(await _host.Get($"/v1/payments/{id}"), 404, "payment-not-found", "payment-not-found");
    }

    [Fact]
    public async Task a_bad_uuid_in_the_path_is_400()
    {
        await AssertProblem(await _host.Get("/v1/payments/not-a-uuid"), 400, "validation", "validation");
    }
}
