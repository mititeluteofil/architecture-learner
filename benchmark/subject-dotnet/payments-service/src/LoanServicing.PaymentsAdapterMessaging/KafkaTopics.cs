using Confluent.Kafka.Admin;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Topics are <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions each, keyed by loan id (ADR-0021).</summary>
public static class KafkaTopics
{
    public const string LoanEvents = "loan.events.v1";
    public const string LoanCommands = "loan.commands.v1";
    public const string LoanReplies = "loan.replies.v1";
    public const string PaymentEvents = "payment.events.v1";
    public const string DeadLetterSuffix = ".dlt";
    public const int Partitions = 6;

    /// <summary>Replication factor -1 is the broker's default, like Spring's <c>TopicBuilder</c> with no replicas.</summary>
    internal static TopicSpecification Topic(string name) => Topic(name, Partitions);

    internal static TopicSpecification DeadLetterOf(string topic) => Topic(topic + DeadLetterSuffix, 1);

    /// <summary>Every topic this service uses, with the dead-letter topics of the two it consumes.</summary>
    internal static IReadOnlyList<TopicSpecification> All() =>
    [
        Topic(LoanCommands),
        Topic(LoanReplies),
        Topic(LoanEvents),
        Topic(PaymentEvents),
        DeadLetterOf(LoanReplies),
        DeadLetterOf(LoanEvents),
    ];

    /// <summary>The saga's command goes to the loan; everything else payments publishes is a payment event.</summary>
    internal static string TopicFor(string eventType) =>
        eventType == "payments.ApplyPaymentToLoan.v1" ? LoanCommands : PaymentEvents;

    private static TopicSpecification Topic(string name, int partitions) => new()
    {
        Name = name,
        NumPartitions = partitions,
        ReplicationFactor = -1,
    };
}
