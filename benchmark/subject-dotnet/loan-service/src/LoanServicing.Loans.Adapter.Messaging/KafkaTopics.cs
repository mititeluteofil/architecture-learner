using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanEventsName = "loan.events.v1";
    public const int Partitions = 6;

    public static TopicSpecification LoanEvents() => new()
    {
        Name = LoanEventsName,
        NumPartitions = Partitions,
        ReplicationFactor = 1,
    };
}

public static class KafkaProducers
{
    /// <summary>Idempotent producer, acks=all, one request in flight so retries keep the order.</summary>
    public static IProducer<string, string> Create(string bootstrapServers) =>
        new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = bootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true,
            MaxInFlight = 1,
        }).Build();
}
