using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace LoanServicing.SystemTests;

/// <summary>
/// A small client of payments-service's HTTP API, the kind a CLI would be built from. The consumer contract tests run
/// it against Pact's mock server.
/// </summary>
internal sealed class PaymentsClient(string baseUrl) : IDisposable
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri(baseUrl) };

    /// <summary>The service refused the request; <see cref="Problem"/> is its RFC 9457 body.</summary>
    internal sealed class Rejected(JsonObject problem) : Exception(problem["detail"]?.ToString())
    {
        public JsonObject Problem { get; } = problem;
    }

    public async Task<JsonObject> Receive(Guid loanId, string amount, string currency, DateOnly receivedOn, string key)
    {
        var body = new JsonObject
        {
            ["loanId"] = loanId.ToString(),
            ["amount"] = new JsonObject { ["amount"] = amount, ["currency"] = currency },
            ["receivedOn"] = receivedOn.ToString("yyyy-MM-dd"),
        };
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(body.ToJsonString()));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments") { Content = content };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await _http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            throw new Rejected(await Read(response));
        }

        response.EnsureSuccessStatusCode();
        return await Read(response);
    }

    public async Task<JsonObject?> Find(Guid paymentId)
    {
        using var response = await _http.GetAsync("/v1/payments/" + paymentId);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await Read(response);
    }

    private static async Task<JsonObject> Read(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();

    public void Dispose() => _http.Dispose();
}
