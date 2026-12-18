using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using PactNet.Matchers;

namespace LoanServicing.SystemTests.Pact;

/// <summary>
/// What a Pact message consumer callback does here: the message of the contract is written, as the real producers
/// would, onto a real topic (keyed by the envelope's subject, the loan id, with the <c>ce_type</c> header), so the
/// consumer under test receives exactly what the contract says the producer sends.
/// </summary>
internal static class KafkaStub
{
    public const string Time = "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]+)?Z$";
    public const string Date = "^[0-9]{4}-[0-9]{2}-[0-9]{2}$";
    public const string Uuid = "^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$";

    public static IMatcher TimeOf(string example) => Match.Regex(example, Time);

    public static async Task Send(string topic, JsonElement envelope)
    {
        var key = envelope.GetProperty("subject").GetString();
        var type = envelope.GetProperty("type").GetString()!;
        using var producer = SystemTestEnvironment.Producer();
        await producer.ProduceAsync(topic, new Message<string, string>
        {
            Key = key!,
            Value = envelope.GetRawText(),
            Headers = new Headers { { "ce_type", Encoding.UTF8.GetBytes(type) } },
        });
    }
}
