using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanCommands = "loan.commands.v1";
    public const string LoanReplies = "loan.replies.v1";
    public const string LoanEvents = "loan.events.v1";
    public const string PaymentEvents = "payment.events.v1";
    public const int Partitions = 6;

    /// <summary>Every topic payments-service publishes to or consumes from, plus the dead-letter topics of what it consumes.</summary>
    public static IReadOnlyList<TopicSpecification> All() =>
    [
        Topic(LoanCommands),
        Topic(LoanReplies),
        Topic(LoanEvents),
        Topic(PaymentEvents),
        Dead(LoanReplies),
        Dead(LoanEvents),
    ];

    /// <summary>Dead-letter topic of a consumed topic (ADR-0024).</summary>
    public static string DeadLetter(string topic) => topic + ".dlt";

    private static TopicSpecification Topic(string name) => new()
    {
        Name = name,
        NumPartitions = Partitions,
        ReplicationFactor = 1,
    };

    private static TopicSpecification Dead(string topic) => new()
    {
        Name = DeadLetter(topic),
        NumPartitions = 1,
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
