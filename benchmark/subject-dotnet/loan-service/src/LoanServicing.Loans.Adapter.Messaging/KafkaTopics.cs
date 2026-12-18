using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanEventsName = "loan.events.v1";
    public const string LoanCommandsName = "loan.commands.v1";
    public const string LoanRepliesName = "loan.replies.v1";
    public const int Partitions = 6;

    public static TopicSpecification LoanEvents() => Topic(LoanEventsName);

    /// <summary>Every topic loan-service publishes to or consumes from, plus the dead-letter topic of what it consumes.</summary>
    public static IReadOnlyList<TopicSpecification> All() =>
    [
        Topic(LoanEventsName),
        Topic(LoanCommandsName),
        Topic(LoanRepliesName),
        new TopicSpecification { Name = DeadLetter(LoanCommandsName), NumPartitions = 1, ReplicationFactor = 1 },
    ];

    /// <summary>Dead-letter topic of a consumed topic (ADR-0024).</summary>
    public static string DeadLetter(string topic) => topic + ".dlt";

    /// <summary>The two replies to a payment command go to <c>loan.replies.v1</c>; everything else is an event.</summary>
    public static string TopicFor(string eventType) =>
        LoanReplies.IsReply(eventType) ? LoanRepliesName : LoanEventsName;

    private static TopicSpecification Topic(string name) => new()
    {
        Name = name,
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
