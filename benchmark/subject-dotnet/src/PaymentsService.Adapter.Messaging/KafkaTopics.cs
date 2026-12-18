namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>Topic names and layout (ADR-0021): <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id. Payments-service
/// publishes <c>payment.events.v1</c> and <c>loan.commands.v1</c>, and consumes <c>loan.replies.v1</c> and
/// <c>loan.events.v1</c>; what it cannot process ends on the matching <c>.dlt</c> topic (ADR-0024). It also
/// declares the topics it consumes, so it can start before loan-service; declaring a topic twice is harmless.</summary>
public static class KafkaTopics
{
    public const string PaymentEvents = "payment.events.v1";
    public const string LoanCommands = "loan.commands.v1";
    public const string LoanReplies = "loan.replies.v1";
    public const string LoanEvents = "loan.events.v1";
    public const string DeadLetterSuffix = ".dlt";
    public const int Partitions = 6;
}
