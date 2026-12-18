using System.Text.Json.Nodes;

namespace LoanServicing.SystemTests;

/// <summary>What a caller of payments-service's HTTP API needs; the consumer side of the HTTP contracts (ADR-0025).</summary>
internal sealed class PaymentsClient(string baseUrl)
{
    internal sealed record Accepted(string Id, string Location, string Status);

    internal async Task<Accepted> Submit(string idempotencyKey, string body)
    {
        HttpResponseMessage response = await Http.Send("POST", baseUrl + "/v1/payments", body, idempotencyKey);
        if ((int)response.StatusCode != 202)
        {
            throw new InvalidOperationException("payment refused: " + (int)response.StatusCode + " " + await response.Content.ReadAsStringAsync());
        }

        JsonNode json = await Http.Json(response);
        return new Accepted(json["id"]!.GetValue<string>(), response.Headers.GetValues("Location").First(), json["status"]!.GetValue<string>());
    }

    internal async Task<JsonNode?> Find(string paymentId)
    {
        HttpResponseMessage response = await Http.Send("GET", baseUrl + "/v1/payments/" + paymentId, null, null);
        return (int)response.StatusCode == 404 ? null : await Http.Json(response);
    }

    internal async Task<int> SubmitStatus(string idempotencyKey, string body) =>
        (int)(await Http.Send("POST", baseUrl + "/v1/payments", body, idempotencyKey)).StatusCode;
}
