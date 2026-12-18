namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>Topic names and layout (ADR-0021): <c>&lt;context&gt;.&lt;kind&gt;.v1</c>, 6 partitions, keyed by loan id. Loan-service
/// publishes <c>loan.events.v1</c> and <c>loan.replies.v1</c> and consumes <c>loan.commands.v1</c>; messages it cannot
/// process end on <c>loan.commands.v1.dlt</c> (ADR-0024).</summary>
public static class KafkaTopics
{
    public const string LoanEvents = "loan.events.v1";
    public const string LoanCommands = "loan.commands.v1";
    public const string LoanReplies = "loan.replies.v1";
    public const string DeadLetterSuffix = ".dlt";
    public const string LoanCommandsDlt = LoanCommands + DeadLetterSuffix;
    public const int Partitions = 6;
}
