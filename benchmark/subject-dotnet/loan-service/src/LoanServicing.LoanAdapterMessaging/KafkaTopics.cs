using Confluent.Kafka.Admin;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions each, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanEvents = "loan.events.v1";
    public const int Partitions = 6;

    /// <summary>Replication factor -1 is the broker's default, like Spring's <c>TopicBuilder</c> with no replicas.</summary>
    internal static TopicSpecification LoanEventsTopic() => new()
    {
        Name = LoanEvents,
        NumPartitions = Partitions,
        ReplicationFactor = -1,
    };
}
