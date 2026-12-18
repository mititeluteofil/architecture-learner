using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>The parts of a received CloudEvents-style envelope the consumers need (ADR-0021).</summary>
internal sealed record Envelope(Guid Id, string Type, JsonNode Data)
{
    public static Envelope Parse(string? json)
    {
        try
        {
            var root = json is null ? null : JsonNode.Parse(json);
            if (root is not JsonObject obj || obj["id"] is null || obj["type"] is null || obj["data"] is null)
            {
                throw new MalformedMessageException("Envelope needs id, type and data");
            }

            return new Envelope(Guid.Parse(obj["id"]!.ToString()), obj["type"]!.ToString(), obj["data"]!);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            throw new MalformedMessageException("Not a valid envelope: " + e.Message, e);
        }
    }
}
