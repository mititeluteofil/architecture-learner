using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace LoanServicing.SystemTests;

/// <summary>The two services' HTTP APIs, as a client sees them.</summary>
internal static class Http
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    internal static async Task<HttpResponseMessage> Send(string method, string url, string? body, string? idempotencyKey)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        request.Content = new StringContent(body ?? "", Encoding.UTF8, "application/json");
        if (body is null)
        {
            request.Content = null;
        }

        return await Client.SendAsync(request);
    }

    internal static async Task<JsonNode> Json(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static string Originate() =>
        $$"""
        {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
         "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateTime.Now.Date.AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}"}
        """;

    /// <summary>Originates and activates a loan of 1000.00 EUR over three months; returns its id.</summary>
    internal static async Task<string> ActiveLoan(int loanPort)
    {
        string baseUrl = "http://localhost:" + loanPort;
        string id = await DraftLoan(loanPort);
        await Send("POST", baseUrl + "/v1/loans/" + id + "/activation", null, null);
        return id;
    }

    internal static async Task<string> DraftLoan(int loanPort)
    {
        HttpResponseMessage created = await Send("POST", "http://localhost:" + loanPort + "/v1/loans", Originate(), Guid.NewGuid().ToString());
        return (await Json(created))["id"]!.GetValue<string>();
    }

    internal static async Task<string> Outstanding(int loanPort, string loanId) =>
        (await Json(await Send("GET", "http://localhost:" + loanPort + "/v1/loans/" + loanId, null, null)))["outstanding"]!["amount"]!.GetValue<string>();

    internal static async Task<string> Pay(int paymentsPort, string loanId, string amount)
    {
        string body = "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}";
        HttpResponseMessage response = await Send("POST", "http://localhost:" + paymentsPort + "/v1/payments", body, Guid.NewGuid().ToString());
        if ((int)response.StatusCode != 202)
        {
            throw new InvalidOperationException("expected 202, got " + (int)response.StatusCode + ": " + await response.Content.ReadAsStringAsync());
        }

        return (await Json(response))["id"]!.GetValue<string>();
    }

    internal static async Task<string> Status(int paymentsPort, string paymentId) =>
        (await Json(await Send("GET", "http://localhost:" + paymentsPort + "/v1/payments/" + paymentId, null, null)))["status"]!.GetValue<string>();

    internal static async Task<bool> Await(TimeSpan timeout, Func<Task<bool>> condition)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return true;
            }

            await Task.Delay(100);
        }

        return await condition();
    }

    internal static Task<bool> AwaitStatus(int paymentsPort, string paymentId, string expected) =>
        Await(TimeSpan.FromSeconds(90), async () =>
        {
            try
            {
                return expected == await Status(paymentsPort, paymentId);
            }
            catch (Exception)
            {
                return false;
            }
        });
}
