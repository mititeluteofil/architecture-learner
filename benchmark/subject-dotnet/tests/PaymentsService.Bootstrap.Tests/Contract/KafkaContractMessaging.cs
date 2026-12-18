using Confluent.Kafka;

namespace LoanServicing.PaymentsService.Bootstrap.Tests.Contract;

/// <summary>
/// The Kafka transport of the contract tests (ADR-0025): the provider verification reads what the application really
/// sent to a topic, and the consumer test really produces to a topic, which the application's own listener then reads.
/// The message payload is the envelope JSON, as a string.
/// <para><see cref="Mark"/> remembers where a topic ends, so that <see cref="Receive"/> sees only what was sent after it.</para>
/// </summary>
internal sealed class KafkaContractMessaging(string bootstrapServers)
{
    private readonly Dictionary<string, List<TopicPartitionOffset>> _marks = [];

    /// <summary>Remembers the end of the topic now.</summary>
    internal void Mark(string topic)
    {
        using var consumer = NewConsumer();
        _marks[topic] = PartitionsOf(topic)
            .Select(p => new TopicPartitionOffset(p, consumer.QueryWatermarkOffsets(p, TimeSpan.FromSeconds(10)).High))
            .ToList();
    }

    /// <summary>Produces <paramref name="value"/> to the topic and waits for the broker's ack.</summary>
    internal void Send(string topic, string value, string? key = null)
    {
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = bootstrapServers }).Build();
        var message = new Message<string, string> { Value = value };
        if (key is not null)
        {
            message.Key = key;
        }

        producer.ProduceAsync(topic, message).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
    }

    /// <summary>
    /// The first record on the topic after the mark (from the start when there is none) that <paramref name="accept"/>
    /// takes, or null when none arrives within <paramref name="timeout"/>.
    /// </summary>
    internal string? Receive(string topic, TimeSpan timeout, Func<string, bool>? accept = null)
    {
        using var consumer = NewConsumer();
        List<TopicPartitionOffset> from;
        if (_marks.TryGetValue(topic, out var marked))
        {
            from = marked;
        }
        else
        {
            from = PartitionsOf(topic).Select(p => new TopicPartitionOffset(p, Offset.Beginning)).ToList();
        }

        consumer.Assign(from);
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var record = consumer.Consume(TimeSpan.FromMilliseconds(200));
            if (record is not null && (accept is null || accept(record.Message.Value)))
            {
                return record.Message.Value;
            }
        }

        return null;
    }

    private IConsumer<string, string> NewConsumer() => new ConsumerBuilder<string, string>(new ConsumerConfig
    {
        BootstrapServers = bootstrapServers,
        GroupId = "contract-" + Guid.NewGuid(),
        EnableAutoCommit = false,
    }).Build();

    private List<TopicPartition> PartitionsOf(string topic)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build();
        return admin.GetMetadata(topic, TimeSpan.FromSeconds(10)).Topics.Single().Partitions
            .Select(p => new TopicPartition(topic, p.PartitionId))
            .ToList();
    }
}
