using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.ComponentModel.DataAnnotations;

namespace LoanServicing.PaymentsService.Adapter.Web;

/// <summary>
/// JSON rules of the API. System.Text.Json already rejects numbers and booleans in string fields (Money amounts
/// are strings, so <c>"amount": 1250.00</c> is a 400, never coerced). Missing members must not silently default
/// either, so generated DTO members that the contract requires are marked JSON-required.
/// </summary>
public static class WebJsonConfiguration
{
    private const string GeneratedNamespace = "LoanServicing.PaymentsService.Adapter.Web.Generated";

    public static void Apply(JsonSerializerOptions options)
    {
        var resolver = options.TypeInfoResolver as DefaultJsonTypeInfoResolver ?? new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(RequireContractMembers);
        options.TypeInfoResolver = resolver;
    }

    /// <summary>
    /// NSwag puts <c>[Required]</c> on reference types and Guid/DateOnly but not on int, decimal or bool, so a
    /// non-nullable value type counts as required too (every such member is required in the contract).
    /// </summary>
    private static void RequireContractMembers(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || info.Type.Namespace != GeneratedNamespace)
        {
            return;
        }

        foreach (var property in info.Properties)
        {
            var nonNullableValue = property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) is null;
            var marked = property.AttributeProvider?.IsDefined(typeof(RequiredAttribute), true) ?? false;
            if (nonNullableValue || marked)
            {
                property.IsRequired = true;
            }
        }
    }
}
