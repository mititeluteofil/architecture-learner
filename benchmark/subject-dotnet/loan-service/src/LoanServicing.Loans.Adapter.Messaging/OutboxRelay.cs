using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>
/// Polls the outbox and sends each message to Kafka, waiting for the broker's ack before the row is marked
/// published (ADR-0020). Delivery is at-least-once: a crash between the ack and the mark sends the row again.
/// The host schedules <see cref="Poll"/>; it can also be called directly.
/// </summary>
public sealed class OutboxRelay(IOutboxSource source, EventEnvelopeSerializer envelopes,
    IProducer<string, string> producer, TimeSpan sendTimeout, ILogger<OutboxRelay> log)
{
    internal const int BatchSize = 100;

    public void Poll()
    {
        try
        {
            var published = source.RelayBatch(BatchSize, Send);
            if (published > 0)
            {
                log.LogDebug("Relayed {Count} outbox message(s)", published);
            }
        }
        catch (Exception e)
        {
            log.LogWarning("Outbox relay batch failed, it will be retried: {Error}", e.Message);
        }
    }

    private void Send(OutboxMessage message)
    {
        var value = envelopes.Envelope(message.Id, message.EventType, message.AggregateId, message.OccurredAt,
            message.Payload);
        var record = new Message<string, string>
        {
            Key = message.AggregateId.ToString(),
            Value = value,
            Headers =
            [
                new Header("ce_id", Encoding.UTF8.GetBytes(message.Id.ToString())),
                new Header("ce_type", Encoding.UTF8.GetBytes(message.EventType)),
            ],
        };
        // The Confluent producer has no max.block.ms, so the timeout bounds the wait for the ack instead.
        var send = producer.ProduceAsync(KafkaTopics.TopicFor(message.EventType), record);
        if (!send.Wait(sendTimeout))
        {
            throw new TimeoutException($"No ack from the broker within {sendTimeout}");
        }

        _ = send.Result;
    }
}
