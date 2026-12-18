using System.Net;
using FluentAssertions;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Model;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static LoanServicing.Payments.Adapter.Web.Tests.PaymentsWebTestHost;

namespace LoanServicing.Payments.Adapter.Web.Tests;

/// <summary>One test per row of the error mapping table (ADR-0014), and the happy paths.</summary>
public sealed class PaymentsControllerTest : IDisposable
{
    private static readonly string LoanId = PaymentFixtures.Loan.ToString();

    private readonly PaymentsWebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task ReceiveAnswers202WithLocationAndTheSagaStatus()
    {
        _host.Receive.Receive(Arg.Any<IReceivePayment.Command>()).Returns(PaymentFixtures.AwaitingLoan());

        var response = await _host.Post(PaymentJson(LoanId, "150.00", "EUR"), "k1");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        response.Headers.Location!.OriginalString.Should().Be("/v1/payments/" + PaymentFixtures.Payment);
        var body = await ReadJson(response);
        body.GetProperty("id").GetString().Should().Be(PaymentFixtures.Payment.ToString());
        body.GetProperty("amount").GetProperty("amount").GetString().Should().Be("150.00");
        body.GetProperty("receivedOn").GetString().Should().Be("2030-01-15");
        body.GetProperty("status").GetString().Should().Be("AWAITING_LOAN");
        body.GetProperty("refunds").GetArrayLength().Should().Be(0);
        body.TryGetProperty("applied", out _).Should().BeFalse();
        body.TryGetProperty("rejectionReason", out _).Should().BeFalse();
        _host.Receive.Received().Receive(new IReceivePayment.Command(
            new LoanId(PaymentFixtures.Loan), PaymentFixtures.EurAmount("150.00"), new DateOnly(2030, 1, 15), "k1"));
    }

    [Fact]
    public async Task GetShowsAppliedExcessAndRefunds()
    {
        _host.Get.Get(Arg.Any<IGetPayment.Query>()).Returns(PaymentFixtures.CompletedWithRefund());

        var response = await _host.Client.GetAsync("/v1/payments/" + PaymentFixtures.Payment);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJson(response);
        body.GetProperty("status").GetString().Should().Be("COMPLETED");
        body.GetProperty("applied").GetProperty("amount").GetString().Should().Be("100.00");
        body.GetProperty("excess").GetProperty("amount").GetString().Should().Be("50.00");
        body.GetProperty("refunds")[0].GetProperty("cause").GetString().Should().Be("EXCESS");
        body.GetProperty("refunds")[0].GetProperty("status").GetString().Should().Be("ISSUED");
    }

    [Fact]
    public async Task MissingIdempotencyKeyIs400Validation()
    {
        var response = await _host.Post(PaymentJson(LoanId, "1.00", "EUR"), idempotencyKey: null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be("/problems/validation");
        body.GetProperty("code").GetString().Should().Be("validation");
        _host.Receive.DidNotReceiveWithAnyArgs().Receive(default!);
    }

    [Fact]
    public async Task ABodyMissingFieldsIs400Validation()
    {
        var response = await _host.Post("{\"loanId\":\"" + LoanId + "\"}", "k");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJson(response)).GetProperty("code").GetString().Should().Be("validation");
    }

    [Fact]
    public async Task AnUnknownCurrencyOrMalformedAmountIs400Validation()
    {
        var unknownCurrency = await _host.Post(PaymentJson(LoanId, "1.00", "ZZZ"), "k");
        unknownCurrency.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJson(unknownCurrency)).GetProperty("code").GetString().Should().Be("validation");

        var malformedAmount = await _host.Post(PaymentJson(LoanId, "not-a-number", "EUR"), "k");
        malformedAmount.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AMalformedPaymentIdIs400Validation()
    {
        var response = await _host.Client.GetAsync("/v1/payments/not-a-uuid");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJson(response)).GetProperty("type").GetString().Should().Be("/problems/validation");
    }

    [Fact]
    public async Task TooManyDecimalsIs422()
    {
        var response = await _host.Post(PaymentJson(LoanId, "1.005", "EUR"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be("/problems/unprocessable-payment");
        body.GetProperty("code").GetString().Should().Be("invalid-payment");
    }

    [Fact]
    public async Task AnUnknownPaymentIs404()
    {
        _host.Get.Get(Arg.Any<IGetPayment.Query>()).Throws(new PaymentNotFound("x"));

        var response = await _host.Client.GetAsync("/v1/payments/" + PaymentFixtures.Payment);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be("/problems/payment-not-found");
        body.GetProperty("code").GetString().Should().Be("payment-not-found");
        body.TryGetProperty("traceId", out _).Should().BeFalse();
    }

    [Fact]
    public async Task AKeyReusedWithAnotherBodyIs422()
    {
        _host.Receive.Receive(Arg.Any<IReceivePayment.Command>()).Throws(new IdempotencyConflict("k"));

        var response = await _host.Post(PaymentJson(LoanId, "1.00", "EUR"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be("/problems/idempotency-conflict");
        body.GetProperty("code").GetString().Should().Be("idempotency-conflict");
    }

    [Fact]
    public async Task ARaceOnTheSameKeyIs409()
    {
        _host.Receive.Receive(Arg.Any<IReceivePayment.Command>()).Throws(new DuplicateIdempotencyKey("k"));

        var response = await _host.Post(PaymentJson(LoanId, "1.00", "EUR"), "k");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJson(response)).GetProperty("code").GetString().Should().Be("duplicate-idempotency-key");
    }
}
