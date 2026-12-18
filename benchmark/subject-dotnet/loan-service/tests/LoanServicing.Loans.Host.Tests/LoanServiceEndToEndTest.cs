using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;

namespace LoanServicing.Loans.Host.Tests;

public sealed class LoanServiceEndToEndTest : IClassFixture<LoanServiceFactory>
{
    private readonly HttpClient _http;

    public LoanServiceEndToEndTest(LoanServiceFactory factory) => _http = factory.CreateClient();

    [Fact]
    public async Task OriginateActivatePayGet()
    {
        var origination = new
        {
            borrowerId = Guid.NewGuid().ToString(),
            principal = new { amount = "1000.00", currency = "EUR" },
            annualInterestRatePercent = 6,
            termMonths = 12,
            firstDueDate = DateOnly.FromDateTime(DateTime.Now).AddMonths(1).ToString("yyyy-MM-dd"),
        };

        var created = await Send(HttpMethod.Post, "/v1/loans", "orig-1", origination);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdBody = await Body(created);
        var id = createdBody["id"]!.GetValue<string>();
        created.Headers.Location!.OriginalString.Should().Be("/v1/loans/" + id);
        createdBody["state"]!.GetValue<string>().Should().Be("DRAFT");

        var activated = await Send(HttpMethod.Post, $"/v1/loans/{id}/activation", null, null);
        activated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(activated))["state"]!.GetValue<string>().Should().Be("ACTIVE");

        var payment = new { amount = new { amount = "100.00", currency = "EUR" } };
        var paid = await Send(HttpMethod.Post, $"/v1/loans/{id}/payments", "pay-1", payment);
        paid.StatusCode.Should().Be(HttpStatusCode.OK);
        var paidBody = await Body(paid);
        paidBody["applied"]!["amount"]!.GetValue<string>().Should().Be("100.00");

        var loan = await Body(await Send(HttpMethod.Get, $"/v1/loans/{id}", null, null));
        var afterPayment = loan["outstandingBalance"]!.ToJsonString();

        // Replaying the payment returns the stored response and does not apply it twice.
        var replay = await Send(HttpMethod.Post, $"/v1/loans/{id}/payments", "pay-1", payment);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        // The stored body comes back from a jsonb column, which reorders keys, so compare structure, not text.
        JsonNode.DeepEquals(await Body(replay), paidBody).Should().BeTrue();

        var afterReplay = await Body(await Send(HttpMethod.Get, $"/v1/loans/{id}", null, null));
        afterReplay["outstandingBalance"]!.ToJsonString().Should().Be(afterPayment);

        var schedule = await Send(HttpMethod.Get, $"/v1/loans/{id}/schedule", null, null);
        schedule.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Body(schedule))["installments"]!.AsArray().Should().HaveCount(12);
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string path, string? key, object? body)
    {
        var request = new HttpRequestMessage(method, path);
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _http.SendAsync(request);
    }

    private static async Task<JsonObject> Body(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(), documentOptions: default)!.AsObject();
}
