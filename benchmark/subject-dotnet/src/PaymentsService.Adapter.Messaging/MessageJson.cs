using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>Strict readers for the envelope JSON; each failure is a <see cref="MalformedMessageException"/>.</summary>
internal static class MessageJson
{
    internal static JsonObject ReadObject(string envelope)
    {
        try
        {
            return JsonNode.Parse(envelope) as JsonObject
                ?? throw new MalformedMessageException("Message is not a JSON object");
        }
        catch (JsonException e)
        {
            throw new MalformedMessageException("Message is not valid JSON", e);
        }
    }

    /// <summary>The string value of <paramref name="field"/>, or null when it is missing or not a string.</summary>
    internal static string? TextOrNull(JsonNode? node, string field) =>
        node is JsonObject obj && obj[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    internal static string Text(JsonNode node, string field) =>
        TextOrNull(node, field) ?? throw new MalformedMessageException($"Field {field} is missing or not a string");

    internal static Guid Uuid(JsonNode node, string field) => ParseUuid(Text(node, field));

    internal static Guid ParseUuid(string text) =>
        Guid.TryParseExact(text, "D", out var id) ? id : throw new MalformedMessageException($"Invalid UUID string: {text}");
}
