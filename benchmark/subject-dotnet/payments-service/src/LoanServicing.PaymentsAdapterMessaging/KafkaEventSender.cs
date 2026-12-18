using Confluent.Kafka;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Waits for the ack (<c>acks=all</c> comes from the producer settings, ADR-0020).</summary>
public sealed class KafkaEventSender : IEventSender
{
    private static readonly TimeSpan AckTimeout = TimeSpan.FromSeconds(15);

    private readonly IProducer<string, string> _producer;

    public KafkaEventSender(IProducer<string, string> producer)
    {
        _producer = producer;
    }

    public void Send(string topic, string key, string value) =>
        _producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = value })
            .WaitAsync(AckTimeout)
            .GetAwaiter()
            .GetResult();
}
