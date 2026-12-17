namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>Topic names and layout (ADR-0021): <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id.</summary>
public static class KafkaTopics
{
    public const string LoanEvents = "loan.events.v1";
    public const int Partitions = 6;
}
