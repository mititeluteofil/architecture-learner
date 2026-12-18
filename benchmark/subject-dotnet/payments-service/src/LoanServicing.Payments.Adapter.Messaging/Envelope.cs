using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>The parts of a received CloudEvents-style envelope the consumers need (ADR-0021).</summary>
internal sealed record Envelope(Guid Id, string Type, DateTimeOffset Time, JsonNode Data)
{
    public static Envelope Parse(string? json, TimeProvider clock)
    {
        try
        {
            var root = json is null ? null : JsonNode.Parse(json);
            if (root is not JsonObject obj || obj["id"] is null || obj["type"] is null || obj["data"] is null)
            {
                throw new MalformedMessageException("Envelope needs id, type and data");
            }

            var time = obj["time"] is { } text
                ? DateTimeOffset.Parse(text.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
                : clock.GetUtcNow();
            return new Envelope(Guid.Parse(obj["id"]!.ToString()), obj["type"]!.ToString(), time, obj["data"]!);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            throw new MalformedMessageException("Not a valid envelope: " + e.Message, e);
        }
    }

    public string Text(string field) => Node(field).ToString();

    public Guid Uuid(string field)
    {
        try
        {
            return Guid.Parse(Text(field));
        }
        catch (FormatException e)
        {
            throw new MalformedMessageException($"Not a uuid: {field} in {Type}", e);
        }
    }

    public JsonNode Node(string field)
    {
        if (Data is not JsonObject data || data[field] is not { } value)
        {
            throw new MalformedMessageException($"Missing {field} in {Type}");
        }

        return value;
    }
}
