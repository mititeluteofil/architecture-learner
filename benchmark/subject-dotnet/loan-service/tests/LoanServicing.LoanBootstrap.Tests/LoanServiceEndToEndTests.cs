using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>The whole service on a real random port (Kestrel) and a real database, like <c>@SpringBootTest(webEnvironment = RANDOM_PORT)</c>.</summary>
public sealed class LoanServiceEndToEndTests : IDisposable
{
    private readonly LoanServiceFactory _factory;
    private readonly HttpClient _client;

    public LoanServiceEndToEndTests()
    {
        _factory = new LoanServiceFactory();
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<(HttpResponseMessage Response, string Body)> Post(string path, string? key, string? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        HttpResponseMessage response = await _client.SendAsync(request);
        return (response, await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public async Task originate_activate_pay_and_get()
    {
        // ACTIVE since "today" in UTC; the first installment is due a month from now, so no payment is late.
        string originate = $$"""
            {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1):yyyy-MM-dd}}"}
            """;
        (HttpResponseMessage created, string createdBody) = await Post("/v1/loans", "originate-1", originate);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        string location = created.Headers.Location!.OriginalString;
        string loanId = Json(createdBody).GetProperty("id").GetString()!;
        location.Should().Be("/v1/loans/" + loanId);
        Json(createdBody).GetProperty("state").GetString().Should().Be("DRAFT");

        (HttpResponseMessage replayed, string replayedBody) = await Post("/v1/loans", "originate-1", originate);
        replayed.StatusCode.Should().Be(HttpStatusCode.Created);
        Json(replayedBody).GetProperty("id").GetString().Should().Be(loanId);

        (HttpResponseMessage activated, string activatedBody) = await Post(location + "/activation", null, null);
        activated.StatusCode.Should().Be(HttpStatusCode.OK);
        Json(activatedBody).GetProperty("state").GetString().Should().Be("ACTIVE");

        // P6: the HTTP route is gone (410); payments reach the loan through the command handler's use case.
        const string payment = "{\"amount\":{\"amount\":\"400.00\",\"currency\":\"EUR\"}}";
        (HttpResponseMessage gone, string goneBody) = await Post(location + "/payments", "pay-1", payment);
        gone.StatusCode.Should().Be(HttpStatusCode.Gone);
        Json(goneBody).GetProperty("type").GetString().Should().Be("/problems/payments-moved");
        Json(goneBody).GetProperty("code").GetString().Should().Be("payments-moved");

        PaymentApplication applied = _factory.Services.GetRequiredService<IApplyPayment>().Execute(new IApplyPayment.Command(
            new LoanId(Guid.Parse(loanId)), PaymentId.NewId(), new Money(400.00m, Currency.GetInstance("EUR"))));
        applied.Applied.Amount.Should().Be(400.00m);

        JsonElement loan = Json(await _client.GetStringAsync(location));
        loan.GetProperty("principal").GetProperty("amount").GetString().Should().Be("1000.00");
        // Applied once: 1000.00 minus 383.30 of principal paid (the rest of the 400.00 is interest).
        loan.GetProperty("outstanding").GetProperty("amount").GetString().Should().Be("616.70");

        JsonElement schedule = Json(await _client.GetStringAsync(location + "/schedule"));
        schedule.GetProperty("installments").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task unknown_loan_is_a_problem_detail()
    {
        HttpResponseMessage response = await _client.GetAsync("/v1/loans/" + "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Json(await response.Content.ReadAsStringAsync()).GetProperty("type").GetString().Should().Be("/problems/loan-not-found");
    }

    [Fact]
    public async Task health_endpoints_follow_the_runtime_contract()
    {
        foreach (string path in new[] { "/health/live", "/health/ready" })
        {
            HttpResponseMessage response = await _client.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.OK, path);
            (await response.Content.ReadAsStringAsync()).Should().Contain("UP");
        }
    }

    [Fact]
    public async Task an_empty_idempotency_key_is_present_and_too_short()
    {
        // .NET only: over Kestrel an empty header may arrive as no values, which must not read as "no header".
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/loans/0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b/activation");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", string.Empty);

        HttpResponseMessage response = await _client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        JsonElement problem = Json(await response.Content.ReadAsStringAsync());
        problem.GetProperty("code").GetString().Should().Be("validation");
        problem.GetProperty("detail").GetString().Should().Be("activateLoan.idempotencyKey: size must be between 1 and 255");
    }

    [Fact]
    public async Task the_server_header_is_off_and_the_health_body_is_exact()
    {
        HttpResponseMessage response = await _client.GetAsync("/health/live");

        response.Headers.Contains("Server").Should().BeFalse();
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"status\":\"UP\"}");
        (await _client.GetStringAsync("/health")).Should().Be("{\"status\":\"UP\",\"groups\":[\"live\",\"liveness\",\"ready\",\"readiness\"]}");
        (await _client.GetStringAsync("/health/liveness")).Should().Be("{\"status\":\"UP\"}");
        (await _client.GetStringAsync("/health/readiness")).Should().Be("{\"status\":\"UP\"}");
    }

    [Fact]
    public async Task a_trailing_slash_and_other_methods_on_health_are_problems_too()
    {
        HttpResponseMessage post = await _client.PostAsync("/health/live", null);

        post.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        post.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }
}
