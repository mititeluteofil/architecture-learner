using System.Net;
using FluentAssertions;

namespace LoanServicing.LoanAdapterWeb.Tests;

/// <summary>P6: payment intake moved to payments-service, so the old route only answers 410 (ADR-0022).</summary>
public sealed class PaymentsControllerTests : IDisposable
{
    private const string Loan = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
    private const string Body = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    [Fact]
    public async Task the_old_payment_route_is_410_gone_with_problem_details()
    {
        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments", Body, "k-1");

        response.StatusCode.Should().Be(HttpStatusCode.Gone);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestSupport.Json(response);
        json.GetProperty("type").GetString().Should().Be("/problems/payments-moved");
        json.GetProperty("status").GetInt32().Should().Be(410);
        json.GetProperty("code").GetString().Should().Be("payments-moved");
        json.GetProperty("replacement").GetString().Should().Be("POST /v1/payments");
    }

    [Fact]
    public async Task it_is_gone_without_a_key_or_a_body_too()
    {
        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments");

        response.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await WebTestSupport.Json(response)).GetProperty("code").GetString().Should().Be("payments-moved");
    }
}
