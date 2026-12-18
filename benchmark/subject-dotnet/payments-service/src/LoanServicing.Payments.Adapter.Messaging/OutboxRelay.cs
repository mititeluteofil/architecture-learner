using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// Polls the outbox and sends each message to its topic, waiting for the broker's ack before the row is marked
/// published (ADR-0020). Delivery is at-least-once. The row holds the finished envelope, topic and key.
/// The host schedules <see cref="Poll"/>.
/// </summary>
public sealed class OutboxRelay(IOutboxSource source, IProducer<string, string> producer, TimeSpan sendTimeout,
    ILogger<OutboxRelay> log)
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
        var record = new Message<string, string>
        {
            Key = message.MessageKey,
            Value = message.Envelope,
            Headers = [new Header("ce_type", Encoding.UTF8.GetBytes(message.EventType))],
        };
        // The Confluent producer has no max.block.ms, so the timeout bounds the wait for the ack instead.
        var send = producer.ProduceAsync(message.Topic, record);
        if (!send.Wait(sendTimeout))
        {
            throw new TimeoutException($"No ack from the broker within {sendTimeout}");
        }

        _ = send.Result;
    }
}
