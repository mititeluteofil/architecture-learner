using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>The real wiring behind WebApplicationFactory (TestServer instead of a random port).</summary>
public sealed class LoanServiceEndToEndTest : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Borrower = "0190a1b2-0000-7000-8000-000000000001";

    private readonly HttpClient _http;

    public LoanServiceEndToEndTest(WebApplicationFactory<Program> factory) => _http = factory.CreateClient();

    // The services read the UTC date, so the tests do too and cannot straddle midnight in a local zone.
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, string? key, string? body)
    {
        var request = new HttpRequestMessage(method, path);
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return _http.SendAsync(request);
    }

    private static async Task<JsonNode> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    private async Task<string> Originate(string key)
    {
        var created = await Send(HttpMethod.Post, "/v1/loans", key, OriginateBody());
        ((int)created.StatusCode).Should().Be(201);
        return created.Headers.Location!.AbsolutePath;
    }

    private static string OriginateBody() =>
        $$"""
        {"borrowerId":"{{Borrower}}","principal":{"amount":"1200.00","currency":"EUR"},
         "annualRatePercent":6,"termMonths":12,"firstDueDate":"{{Today.AddMonths(1):yyyy-MM-dd}}"}
        """;

    private static string Payment(string amount, string currency) =>
        $$"""{"amount":{"amount":"{{amount}}","currency":"{{currency}}"},"receivedOn":"{{Today:yyyy-MM-dd}}"}""";

    [Fact]
    public async Task originate_activate_pay_and_get()
    {
        var key = Guid.NewGuid().ToString();
        var created = await Send(HttpMethod.Post, "/v1/loans", key, OriginateBody());
        ((int)created.StatusCode).Should().Be(201);
        var loan = created.Headers.Location!.AbsolutePath;
        loan.Should().StartWith("/v1/loans/");
        (await Body(created))["state"]!.GetValue<string>().Should().Be("DRAFT");

        // Replaying the origination returns the same loan and creates no second one.
        var replayed = await Send(HttpMethod.Post, "/v1/loans", key, OriginateBody());
        ((int)replayed.StatusCode).Should().Be(201);
        replayed.Headers.Location!.AbsolutePath.Should().Be(loan);

        var activated = await Send(HttpMethod.Post, loan + "/activation", null, null);
        ((int)activated.StatusCode).Should().Be(200);
        (await Body(activated))["state"]!.GetValue<string>().Should().Be("ACTIVE");

        var payKey = Guid.NewGuid().ToString();
        var paid = await Send(HttpMethod.Post, loan + "/payments", payKey, Payment("100.00", "EUR"));
        ((int)paid.StatusCode).Should().Be(200);
        var paidJson = await Body(paid);
        paidJson["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");

        // A replayed payment answers the same and is applied only once.
        var paidAgain = await Send(HttpMethod.Post, loan + "/payments", payKey, Payment("100.00", "EUR"));
        ((int)paidAgain.StatusCode).Should().Be(200);
        (await Body(paidAgain))["paymentId"]!.GetValue<string>().Should().Be(paidJson["paymentId"]!.GetValue<string>());

        var fetched = await Send(HttpMethod.Get, loan, null, null);
        ((int)fetched.StatusCode).Should().Be(200);
        // 6% on 1200.00 over 12 months: first interest is 6.00, so 94.00 of the 100.00 repays principal, once.
        var fetchedJson = await Body(fetched);
        fetchedJson["outstanding"]!["amount"]!.GetValue<string>().Should().Be("1106.00");
        fetchedJson["state"]!.GetValue<string>().Should().Be("ACTIVE");

        var schedule = await Send(HttpMethod.Get, loan + "/schedule", null, null);
        ((int)schedule.StatusCode).Should().Be(200);
        var scheduleJson = await Body(schedule);
        scheduleJson["installments"]!.AsArray().Should().HaveCount(12);
        scheduleJson["installments"]![0]!["interestPaid"]!["amount"]!.GetValue<string>().Should().Be("6.00");
    }

    [Fact]
    public async Task errors_come_back_as_problem_details()
    {
        var loan = await Originate(Guid.NewGuid().ToString());
        var draft = await Originate(Guid.NewGuid().ToString());
        await Send(HttpMethod.Post, loan + "/activation", null, null);

        var mismatch = await Send(HttpMethod.Post, loan + "/payments", Guid.NewGuid().ToString(), Payment("10.00", "USD"));
        // No exchange rate is configured, so the mismatch is not converted.
        ((int)mismatch.StatusCode).Should().Be(422);
        var mismatchJson = await Body(mismatch);
        mismatchJson["code"]!.GetValue<string>().Should().Be("currency-mismatch");
        mismatchJson["type"]!.GetValue<string>().Should().Be("/problems/unprocessable-amount");

        var draftPayment = await Send(HttpMethod.Post, draft + "/payments", Guid.NewGuid().ToString(), Payment("10.00", "EUR"));
        ((int)draftPayment.StatusCode).Should().Be(409);
        (await Body(draftPayment))["code"]!.GetValue<string>().Should().Be("illegal-transition");

        var unknown = await Send(HttpMethod.Get, "/v1/loans/0190a1b2-0000-7000-8000-0000000000ff", null, null);
        ((int)unknown.StatusCode).Should().Be(404);
        (await Body(unknown))["code"]!.GetValue<string>().Should().Be("loan-not-found");
        unknown.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task a_numeric_amount_is_rejected()
    {
        var loan = await Originate(Guid.NewGuid().ToString());
        await Send(HttpMethod.Post, loan + "/activation", null, null);

        var response = await Send(HttpMethod.Post, loan + "/payments", Guid.NewGuid().ToString(),
            $$"""{"amount":{"amount":1250.00,"currency":"EUR"},"receivedOn":"{{Today:yyyy-MM-dd}}"}""");

        ((int)response.StatusCode).Should().Be(400);
        (await Body(response))["code"]!.GetValue<string>().Should().Be("validation");
    }

    [Fact]
    public async Task a_delinquency_run_is_accepted()
    {
        var loan = await Originate(Guid.NewGuid().ToString());
        var loanId = loan[(loan.LastIndexOf('/') + 1)..];
        await Send(HttpMethod.Post, loan + "/activation", null, null);

        var run = await Send(HttpMethod.Post, "/v1/delinquency-runs", null, $$"""{"loanId":"{{loanId}}"}""");
        ((int)run.StatusCode).Should().Be(202);
        (await run.Content.ReadAsStringAsync()).Should().BeEmpty();

        var unknown = await Send(HttpMethod.Post, "/v1/delinquency-runs", null,
            """{"loanId":"0190a1b2-0000-7000-8000-0000000000ff"}""");
        ((int)unknown.StatusCode).Should().Be(404);
    }
}
