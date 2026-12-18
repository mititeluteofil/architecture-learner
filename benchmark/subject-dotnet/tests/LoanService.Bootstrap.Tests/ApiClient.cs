using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>The loan API as the tests use it, over real HTTP.</summary>
internal sealed class ApiClient(HttpClient http, IApplyPayment? applyPayment = null)
{
    internal const string Borrower = "0190a1b2-0000-7000-8000-000000000001";

    // The services read the UTC date, so the tests do too.
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    internal Task<HttpResponseMessage> Send(HttpMethod method, string path, string? key, string? body)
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

        return http.SendAsync(request);
    }

    /// <summary>
    /// Status of the answer. The TestServer rethrows what Kestrel would turn into a 500, so an unhandled exception
    /// counts as 500 here.
    /// </summary>
    internal static async Task<int> StatusOf(Task<HttpResponseMessage> response)
    {
        try
        {
            return (int)(await response).StatusCode;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return 500;
        }
    }

    internal static async Task<JsonNode> Body(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    /// <summary>Originates a loan and returns its path, e.g. <c>/v1/loans/&lt;uuid&gt;</c>.</summary>
    internal async Task<string> Originate()
    {
        var created = await Send(HttpMethod.Post, "/v1/loans", Guid.NewGuid().ToString(),
            $$"""
            {"borrowerId":"{{Borrower}}","principal":{"amount":"1200.00","currency":"EUR"},
             "annualRatePercent":6,"termMonths":12,"firstDueDate":"{{Today.AddMonths(1):yyyy-MM-dd}}"}
            """);
        if ((int)created.StatusCode != 201)
        {
            throw new InvalidOperationException($"Origination failed: {created}");
        }

        return created.Headers.Location!.AbsolutePath;
    }

    internal Task<HttpResponseMessage> Activate(string loan) => Send(HttpMethod.Post, loan + "/activation", null, null);

    internal Task<HttpResponseMessage> Activate(string loan, string key) =>
        Send(HttpMethod.Post, loan + "/activation", key, null);

    /// <summary>
    /// Applies a payment through the <see cref="IApplyPayment"/> use case, in-process: payments reach loan-service over
    /// Kafka (ADR-0023) and its HTTP endpoint answers 410.
    /// </summary>
    internal PaymentApplication Pay(string loan, string amount) =>
        applyPayment!.Handle(new IApplyPayment.Command(
            new LoanId(IdOf(loan)), new PaymentId(Guid.NewGuid()), new Money(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Currency.Of("EUR")), Today));

    internal Task<HttpResponseMessage> RunDelinquency(string loan, string key) =>
        Send(HttpMethod.Post, "/v1/delinquency-runs", key, $$"""{"loanId":"{{IdOf(loan)}}"}""");

    internal Task<HttpResponseMessage> Close(string loan) => Send(HttpMethod.Post, loan + "/closure", null, null);

    internal Task<HttpResponseMessage> Get(string loan) => Send(HttpMethod.Get, loan, null, null);

    internal static Guid IdOf(string loanPath) => Guid.Parse(loanPath[(loanPath.LastIndexOf('/') + 1)..]);

    internal static async Task<string> StateOf(HttpResponseMessage response) =>
        (await Body(response))["state"]!.GetValue<string>();
}
