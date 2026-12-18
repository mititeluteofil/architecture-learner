using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// Builds the CloudEvents-attribute JSON envelope of ADR-0021. The envelope <c>id</c> is the outbox row id, so a
/// consumer sees the same id when the relay sends a message twice. A saga resend is a new outbox row with a new
/// envelope id but the same <c>commandId</c> in <c>data</c>, which is what loan-service dedupes on.
/// </summary>
public sealed class EnvelopeSerializer
{
    internal const string Source = "/payments-service";
    internal const string SchemaBase = "https://architecturelearner.dev/contracts/";

    public string Serialize(IOutbox.Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        JsonNode? data;
        try
        {
            data = JsonNode.Parse(message.Payload);
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"Outbox message {message.Id} is not valid JSON", e);
        }

        var envelope = new JsonObject
        {
            ["id"] = message.Id.ToString(),
            ["type"] = message.EventType,
            ["source"] = Source,
            ["subject"] = message.AggregateId.ToString(),
            ["time"] = IsoInstant(message.OccurredAt),
            ["dataschema"] = DataSchema(message.EventType, message.Topic),
            ["data"] = data,
        };
        return envelope.ToJsonString();
    }

    /// <summary>
    /// <c>loan.ApplyPaymentToLoan.v1</c> on <c>loan.commands.v1</c> is described by
    /// <c>commands/loan/ApplyPaymentToLoan.v1.json</c>; the kind is the middle part of the topic name.
    /// </summary>
    internal static string DataSchema(string eventType, string topic)
    {
        var dot = eventType.IndexOf('.');
        var kind = topic.Split('.')[1];
        return SchemaBase + kind + "/" + eventType[..dot] + "/" + eventType[(dot + 1)..] + ".json";
    }

    /// <summary>Java's <c>ISO_INSTANT</c>: UTC, and a fraction of 0, 3, 6 or 9 digits.</summary>
    internal static string IsoInstant(DateTimeOffset time)
    {
        var utc = time.ToUniversalTime();
        var nanos = utc.Ticks % TimeSpan.TicksPerSecond * 100;
        var text = utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        string fraction;
        if (nanos == 0)
        {
            fraction = "";
        }
        else if (nanos % 1_000_000 == 0)
        {
            fraction = "." + (nanos / 1_000_000).ToString("D3", CultureInfo.InvariantCulture);
        }
        else if (nanos % 1_000 == 0)
        {
            fraction = "." + (nanos / 1_000).ToString("D6", CultureInfo.InvariantCulture);
        }
        else
        {
            fraction = "." + nanos.ToString("D9", CultureInfo.InvariantCulture);
        }

        return text + fraction + "Z";
    }
}
