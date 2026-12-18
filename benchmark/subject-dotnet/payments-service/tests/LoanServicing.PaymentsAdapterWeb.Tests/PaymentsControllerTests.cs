using System.Net;
using FluentAssertions;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Status = LoanServicing.PaymentsApplication.Port.In.IGetPayment.Status;

namespace LoanServicing.PaymentsAdapterWeb.Tests;

public sealed class PaymentsControllerTests : IDisposable
{
    private static readonly Guid Loan = Guid.Parse("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private static readonly string Body = "{\"loanId\":\"" + Loan
        + "\",\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"},\"receivedOn\":\"2030-01-10\"}";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    private static Money EurOf(string amount) => new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static IGetPayment.View View(Status status)
    {
        var payment = new Payment(PaymentId.NewId(), new LoanId(Loan), EurOf("400.00"), new DateOnly(2030, 1, 10), null, null, null);
        return new IGetPayment.View(payment, status, null);
    }

    private Task<HttpResponseMessage> Submit(string body, string? key) => _web.Post("/v1/payments", body, key);

    private static async Task AssertProblem(HttpResponseMessage response, int status, string type, string code)
    {
        ((int)response.StatusCode).Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestSupport.Json(response);
        json.GetProperty("type").GetString().Should().Be(type);
        json.GetProperty("status").GetInt32().Should().Be(status);
        json.GetProperty("code").GetString().Should().Be(code);
    }

    [Fact]
    public async Task a_payment_is_accepted_202_with_a_location_and_the_command()
    {
        var created = View(Status.AWAITING_LOAN);
        _web.ReceivePayment.Execute(Arg.Any<IReceivePayment.Command>()).Returns(created);

        HttpResponseMessage response = await Submit(Body, _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Headers.GetValues("Location").Should().Equal("/v1/payments/" + created.Payment.Id);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("id").GetString().Should().Be(created.Payment.Id.ToString());
        json.GetProperty("status").GetString().Should().Be("AWAITING_LOAN");
        json.GetProperty("amount").GetProperty("amount").GetString().Should().Be("400.00");
        json.GetProperty("loanId").GetString().Should().Be(Loan.ToString());

        var command = WebTestSupport.Captured<IReceivePayment.Command>(_web.ReceivePayment);
        command.LoanId.Should().Be(new LoanId(Loan));
        command.Amount.Should().Be(EurOf("400.00"));
        command.ReceivedOn.Should().Be(new DateOnly(2030, 1, 10));
    }

    [Fact]
    public async Task received_on_is_optional()
    {
        _web.ReceivePayment.Execute(Arg.Any<IReceivePayment.Command>()).Returns(View(Status.AWAITING_LOAN));

        (await Submit(Body.Replace(",\"receivedOn\":\"2030-01-10\"", ""), _web.Key)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        WebTestSupport.Captured<IReceivePayment.Command>(_web.ReceivePayment).ReceivedOn.Should().BeNull();
    }

    [Fact]
    public async Task a_replay_runs_the_use_case_once_and_returns_the_same_payment()
    {
        _web.ReceivePayment.Execute(Arg.Any<IReceivePayment.Command>()).Returns(View(Status.AWAITING_LOAN));

        HttpResponseMessage first = await Submit(Body, _web.Key);
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        string firstBody = await first.Content.ReadAsStringAsync();
        HttpResponseMessage second = await Submit(Body, _web.Key);

        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await second.Content.ReadAsStringAsync()).Should().Be(firstBody);
        second.Headers.Contains("Location").Should().BeTrue();
        _web.ReceivePayment.Received(1).Execute(Arg.Any<IReceivePayment.Command>());
    }

    [Fact]
    public async Task another_body_with_the_same_key_is_422()
    {
        _web.ReceivePayment.Execute(Arg.Any<IReceivePayment.Command>()).Returns(View(Status.AWAITING_LOAN));
        (await Submit(Body, _web.Key)).StatusCode.Should().Be(HttpStatusCode.Accepted);

        await AssertProblem(await Submit(Body.Replace("400.00", "401.00"), _web.Key), 422, "/problems/idempotency-conflict", "idempotency-conflict");
        _web.ReceivePayment.Received(1).Execute(Arg.Any<IReceivePayment.Command>());
    }

    [Fact]
    public async Task a_missing_key_is_400()
    {
        await AssertProblem(await Submit(Body, null), 400, "/problems/validation", "validation");
        _web.ReceivePayment.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_negative_amount_is_422() =>
        await AssertProblem(await Submit(Body.Replace("400.00", "-5.00"), _web.Key), 422, "/problems/invalid-payment", "invalid-payment");

    [Fact]
    public async Task an_over_precise_amount_is_422() =>
        await AssertProblem(await Submit(Body.Replace("400.00", "10.001"), _web.Key), 422, "/problems/invalid-payment", "invalid-payment");

    [Fact]
    public async Task the_domains_refusal_is_422()
    {
        _web.ReceivePayment.Execute(Arg.Any<IReceivePayment.Command>()).Throws(new InvalidPayment("A payment must be positive"));

        await AssertProblem(await Submit(Body.Replace("400.00", "0.00"), _web.Key), 422, "/problems/invalid-payment", "invalid-payment");
    }

    [Fact]
    public async Task a_numeric_amount_is_400() =>
        await AssertProblem(await Submit(Body.Replace("\"400.00\"", "400.00"), _web.Key), 400, "/problems/validation", "validation");

    [Fact]
    public async Task an_unknown_currency_is_400() =>
        await AssertProblem(await Submit(Body.Replace("EUR", "ZZZ"), _web.Key), 400, "/problems/validation", "validation");

    [Fact]
    public async Task a_missing_loan_id_is_400() =>
        await AssertProblem(await Submit(Body.Replace("\"loanId\":\"" + Loan + "\",", ""), _web.Key), 400, "/problems/validation", "validation");

    [Fact]
    public async Task malformed_json_is_400() =>
        await AssertProblem(await Submit("{", _web.Key), 400, "/problems/validation", "validation");

    [Fact]
    public async Task a_payment_is_read_with_its_status_and_outcome()
    {
        var payment = new Payment(PaymentId.NewId(), new LoanId(Loan), EurOf("400.00"), new DateOnly(2030, 1, 10),
            EurOf("350.00"), EurOf("50.00"), null);
        _web.GetPayment.Execute(payment.Id).Returns(new IGetPayment.View(payment, Status.COMPLETED, EurOf("50.00")));

        HttpResponseMessage response = await _web.Get("/v1/payments/" + payment.Id);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await WebTestSupport.Json(response);
        json.GetProperty("status").GetString().Should().Be("COMPLETED");
        json.GetProperty("applied").GetProperty("amount").GetString().Should().Be("350.00");
        json.GetProperty("refunded").GetProperty("amount").GetString().Should().Be("50.00");
        json.TryGetProperty("rejectionReason", out _).Should().BeFalse();
    }

    [Fact]
    public async Task a_rejected_payment_shows_why()
    {
        var payment = new Payment(PaymentId.NewId(), new LoanId(Loan), EurOf("400.00"), new DateOnly(2030, 1, 10),
            null, null, RejectionReason.LOAN_CLOSED);
        _web.GetPayment.Execute(payment.Id).Returns(new IGetPayment.View(payment, Status.REFUNDED, EurOf("400.00")));

        var json = await WebTestSupport.Json(await _web.Get("/v1/payments/" + payment.Id));

        json.GetProperty("status").GetString().Should().Be("REFUNDED");
        json.GetProperty("rejectionReason").GetString().Should().Be("LOAN_CLOSED");
        json.GetProperty("refunded").GetProperty("amount").GetString().Should().Be("400.00");
    }

    [Fact]
    public async Task an_unknown_payment_is_404()
    {
        _web.GetPayment.Execute(Arg.Any<PaymentId>()).Throws(new PaymentNotFound("nope"));

        await AssertProblem(await _web.Get("/v1/payments/" + Guid.NewGuid()), 404, "/problems/payment-not-found", "payment-not-found");
    }

    [Fact]
    public async Task a_malformed_payment_id_is_400() =>
        await AssertProblem(await _web.Get("/v1/payments/not-a-uuid"), 400, "/problems/validation", "validation");

    [Fact]
    public async Task an_unexpected_failure_is_500_without_leaking_the_message()
    {
        _web.GetPayment.Execute(Arg.Any<PaymentId>()).Throws(new InvalidOperationException("secret internals"));

        await AssertProblem(await _web.Get("/v1/payments/" + Guid.NewGuid()), 500, "/problems/internal-error", "internal-error");
        var json = await WebTestSupport.Json(await _web.Get("/v1/payments/" + Guid.NewGuid()));
        json.GetProperty("detail").GetString().Should().Be("An unexpected error occurred");
    }
}
