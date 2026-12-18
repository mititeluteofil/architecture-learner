using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// The JSON the service reads and writes, set up to behave like the Jackson of the Java service: property names are
/// case-sensitive, null members are left out, a number is never read as a string, and the text is not escaped more
/// than Jackson does.
/// </summary>
internal static class WebJson
{
    internal static readonly JsonSerializerOptions Options = Create();

    internal static string Serialize(object? value) =>
        value is null ? "null" : JsonSerializer.Serialize(value, value.GetType(), Options);

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = null,
            PropertyNameCaseInsensitive = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.Strict,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false,
        };
        options.Converters.Add(new JacksonInt32Converter());
        options.Converters.Add(new JacksonGuidConverter());
        options.Converters.Add(new JacksonDateConverter());
        return options;
    }
}
