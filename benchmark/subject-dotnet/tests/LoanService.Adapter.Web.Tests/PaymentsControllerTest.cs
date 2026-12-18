using FluentAssertions;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

/// <summary>ADR-0022: the loan payment endpoint moved to payments-service and answers 410 with a pointer.</summary>
public sealed class PaymentsControllerTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task the_old_payment_endpoint_answers_410_with_a_problem_pointing_to_payments_service()
    {
        var response = await _host.Post($"/v1/loans/{TestLoans.Active().Id}/payments", "p1",
            """{"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}""");

        ((int)response.StatusCode).Should().Be(410);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestHost.Json(response);
        json["type"]!.GetValue<string>().Should().Be("/problems/payments-moved");
        json["code"]!.GetValue<string>().Should().Be("payments-moved");
        json["status"]!.GetValue<int>().Should().Be(410);
        json["detail"]!.GetValue<string>().Should().Contain("POST /v1/payments");
        json["paymentsEndpoint"]!.GetValue<string>().Should().Be("POST /v1/payments");
    }

    [Fact]
    public async Task it_answers_410_whatever_the_request_looks_like()
    {
        var response = await _host.Post($"/v1/loans/{Guid.NewGuid()}/payments");

        ((int)response.StatusCode).Should().Be(410);
        (await WebTestHost.Json(response))["code"]!.GetValue<string>().Should().Be("payments-moved");
    }
}
