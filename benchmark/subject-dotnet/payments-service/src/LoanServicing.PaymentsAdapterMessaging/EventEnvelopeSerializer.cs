using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using static LoanServicing.PaymentsApplication.Port.Out.IOutboxStore;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Builds the CloudEvents-attribute JSON envelope (ADR-0021) from an outbox row. The envelope <c>id</c> is the row id,
/// so a redelivery after a crash carries the same <c>id</c> and consumers can drop the duplicate (ADR-0024).
/// </summary>
public sealed class EventEnvelopeSerializer
{
    internal const string Source = "/payments-service";
    internal const string SchemaBase = "https://schemas.loan-servicing.example/events/payments/";

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Serialize(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        JsonNode? data;
        try
        {
            data = JsonNode.Parse(message.Payload);
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException("Outbox row " + message.Id + " has an unreadable payload", e);
        }

        var envelope = new JsonObject
        {
            ["id"] = message.Id.ToString(),
            ["type"] = message.EventType,
            ["source"] = Source,
            ["subject"] = message.AggregateId.ToString(),
            ["time"] = InstantText.Format(message.OccurredAt),
            ["dataschema"] = SchemaBase + SchemaFile(message.EventType),
            ["data"] = data,
        };
        return envelope.ToJsonString(Options);
    }

    /// <summary><c>payments.PaymentCompleted.v1</c> is described by <c>PaymentCompleted.v1.json</c>.</summary>
    internal static string SchemaFile(string eventType)
    {
        int dot = eventType.IndexOf('.', StringComparison.Ordinal);
        return eventType[(dot + 1)..] + ".json";
    }
}
