using Confluent.Kafka.Admin;
using LoanServicing.LoanApplication.Port.Out;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions each, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanEvents = "loan.events.v1";
    public const string LoanCommands = "loan.commands.v1";
    public const string LoanReplies = "loan.replies.v1";
    public const string DeadLetterSuffix = ".dlt";
    public const int Partitions = 6;

    /// <summary>Replication factor -1 is the broker's default, like Spring's <c>TopicBuilder</c> with no replicas.</summary>
    internal static TopicSpecification LoanEventsTopic() => Topic(LoanEvents, Partitions);

    internal static TopicSpecification LoanCommandsTopic() => Topic(LoanCommands, Partitions);

    internal static TopicSpecification LoanRepliesTopic() => Topic(LoanReplies, Partitions);

    internal static TopicSpecification DeadLetterOf(string topic) => Topic(topic + DeadLetterSuffix, 1);

    /// <summary>Every topic this service uses, with the dead-letter topic of the commands.</summary>
    internal static IReadOnlyList<TopicSpecification> All() =>
        [LoanEventsTopic(), LoanCommandsTopic(), DeadLetterOf(LoanCommands), LoanRepliesTopic()];

    /// <summary>Replies share the outbox table with the events and are told apart by type (ADR-0020, ADR-0021).</summary>
    internal static string TopicFor(string eventType) => eventType switch
    {
        "loan.PaymentAppliedToLoan.v1" or "loan.PaymentRejectedByLoan.v1" => LoanReplies,
        _ => LoanEvents,
    };

    internal static string TopicFor(IOutboxStore.OutboxMessage message) => TopicFor(message.EventType);

    private static TopicSpecification Topic(string name, int partitions) => new()
    {
        Name = name,
        NumPartitions = partitions,
        ReplicationFactor = -1,
    };
}
