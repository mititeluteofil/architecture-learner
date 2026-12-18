using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>JSON the way Jackson writes it: compact, and without escaping '&lt;', '+' and non-ASCII text.</summary>
internal static class JsonText
{
    internal static readonly JsonWriterOptions Writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static string Compact(JsonNode? node) => node is null ? "null" : node.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    internal static JsonNode? Read(string json)
    {
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException("Stored response is not JSON", e);
        }
    }
}
