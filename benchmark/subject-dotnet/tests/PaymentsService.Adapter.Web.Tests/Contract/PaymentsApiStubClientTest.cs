using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using PactNet;
using PactNet.Matchers;

namespace LoanServicing.PaymentsService.Adapter.Web.Tests.Contract;

/// <summary>
/// A consumer of the payments API (a CLI or another service) runs against a PactNet mock server that serves the same
/// four interactions the controller is verified against (ADR-0025); Spring's Stub Runner has no .NET counterpart.
/// The pact this test generates goes under <c>bin</c> and is compared with the committed one.
/// </summary>
public sealed class PaymentsApiStubClientTest
{
    private const string Loan = "0190a1b2-0000-7000-8000-0000000000c1";
    private const string Accepted = "0190a1b2-0000-7000-8000-0000000000b1";
    private const string Known = "0190a1b2-0000-7000-8000-0000000000b2";
    private const string Unknown = "0190a1b2-0000-7000-8000-0000000000ff";
    private const string Problem = "application/problem+json";

    private static readonly string PactDir = Path.Combine(AppContext.BaseDirectory, "generated-pacts");

    private static object Money(string amount) => new { amount, currency = "EUR" };

    private static object Request(string amount) =>
        new { loanId = Loan, amount = Money(amount), receivedOn = "2026-03-01" };

    private static StringContent Json(object body) =>
        new(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    [Fact]
    public async Task a_client_gets_the_answers_of_the_contract_and_the_generated_pact_matches_the_committed_one()
    {
        var pact = Pact.V4("payments-api-client", "payments-service", new PactConfig { PactDir = PactDir })
            .WithHttpInteractions();

        pact.UponReceiving("shouldAcceptPayment")
            .WithRequest(HttpMethod.Post, "/v1/payments")
            .WithHeader("Idempotency-Key", "0190a1b2-0000-7000-8000-0000000000a1")
            .WithJsonBody(Request("100.00"))
            .WillRespond()
            .WithStatus(HttpStatusCode.Accepted)
            .WithHeader("Location", Match.Regex(
                $"http://localhost/v1/payments/{Accepted}", "http://localhost/v1/payments/[0-9a-f-]{36}"))
            .WithJsonBody(new
            {
                paymentId = Match.Regex(Accepted, "[0-9a-f-]{36}"),
                loanId = Loan,
                amount = Money("100.00"),
                receivedOn = "2026-03-01",
                status = "AWAITING_LOAN",
            });

        pact.UponReceiving("shouldRejectNonPositiveAmount")
            .WithRequest(HttpMethod.Post, "/v1/payments")
            .WithHeader("Idempotency-Key", "0190a1b2-0000-7000-8000-0000000000a2")
            .WithJsonBody(Request("0.00"))
            .WillRespond()
            .WithStatus(HttpStatusCode.UnprocessableEntity)
            .WithHeader("Content-Type", Problem)
            .WithJsonBody(new
            {
                type = Match.Equality("/problems/invalid-amount"),
                code = Match.Equality("invalid-amount"),
                status = 422,
            });

        pact.UponReceiving("shouldReturn404ForUnknownPayment")
            .WithRequest(HttpMethod.Get, $"/v1/payments/{Unknown}")
            .WillRespond()
            .WithStatus(HttpStatusCode.NotFound)
            .WithHeader("Content-Type", Problem)
            .WithJsonBody(new { type = "/problems/payment-not-found", code = "payment-not-found", status = 404 });

        pact.UponReceiving("shouldReturnPayment")
            .WithRequest(HttpMethod.Get, $"/v1/payments/{Known}")
            .WillRespond()
            .WithStatus(HttpStatusCode.OK)
            .WithJsonBody(new
            {
                paymentId = Known,
                loanId = Loan,
                amount = Money("100.00"),
                receivedOn = "2026-03-01",
                status = "COMPLETED",
            });

        await pact.VerifyAsync(async context =>
        {
            using var client = new HttpClient { BaseAddress = context.MockServerUri };

            var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments") { Content = Json(Request("100.00")) };
            request.Headers.Add("Idempotency-Key", "0190a1b2-0000-7000-8000-0000000000a1");
            var accepted = await client.SendAsync(request);
            accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
            accepted.Headers.Location!.ToString().Should().Be($"http://localhost/v1/payments/{Accepted}");
            var acceptedBody = await accepted.Content.ReadAsStringAsync();
            acceptedBody.Should().Contain("AWAITING_LOAN").And.Contain(Accepted);

            request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments") { Content = Json(Request("0.00")) };
            request.Headers.Add("Idempotency-Key", "0190a1b2-0000-7000-8000-0000000000a2");
            var rejected = await client.SendAsync(request);
            rejected.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await rejected.Content.ReadAsStringAsync()).Should().Contain("/problems/invalid-amount");

            var missing = await client.GetAsync($"/v1/payments/{Unknown}");
            missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await missing.Content.ReadAsStringAsync()).Should().Contain("payment-not-found");

            var known = await client.GetAsync($"/v1/payments/{Known}");
            known.StatusCode.Should().Be(HttpStatusCode.OK);
            (await known.Content.ReadAsStringAsync()).Should().Contain("COMPLETED");
        });

        AssertSameInteractions(
            Path.Combine(AppContext.BaseDirectory, "pacts", "payments-api-client-payments-service.json"),
            Path.Combine(PactDir, "payments-api-client-payments-service.json"));
    }

    /// <summary>Same descriptions, requests and response status and bodies; matching rules and member order are not compared.</summary>
    private static void AssertSameInteractions(string committedFile, string generatedFile)
    {
        static List<JsonNode> Read(string file) =>
            JsonNode.Parse(File.ReadAllText(file))!["interactions"]!.AsArray()
                .Select(i => (JsonNode)new JsonObject
                {
                    ["description"] = i!["description"]!.DeepClone(),
                    ["method"] = i["request"]!["method"]!.DeepClone(),
                    ["path"] = i["request"]!["path"]!.DeepClone(),
                    ["requestBody"] = i["request"]!["body"]?["content"]?.DeepClone(),
                    ["status"] = i["response"]!["status"]!.DeepClone(),
                    ["responseBody"] = i["response"]!["body"]?["content"]?.DeepClone(),
                    ["responseContentType"] = i["response"]!["headers"]?["Content-Type"]?.DeepClone(),
                })
                .OrderBy(i => i["description"]!.GetValue<string>(), StringComparer.Ordinal)
                .ToList();

        var generated = Read(generatedFile);
        var committed = Read(committedFile);
        generated.Should().HaveCount(committed.Count);
        for (var i = 0; i < committed.Count; i++)
        {
            JsonNode.DeepEquals(generated[i], committed[i]).Should()
                .BeTrue($"interaction {committed[i]["description"]} must match: {generated[i]} vs {committed[i]}");
        }
    }
}
