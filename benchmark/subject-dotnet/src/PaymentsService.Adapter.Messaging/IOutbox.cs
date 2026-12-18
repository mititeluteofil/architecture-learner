namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// What the relay and the janitor need from the outbox table. The messaging adapter may not use the database
/// libraries or depend on the persistence adapter, so bootstrap implements this over the persistence adapter's SQL.
/// <see cref="LockBatch"/> and the calls that follow it are made inside one transaction.
/// </summary>
public interface IOutbox
{
    /// <summary>
    /// A stored command or event; <c>Payload</c> is the JSON of the envelope's <c>data</c>, <c>Topic</c> where it
    /// goes and <c>Key</c> the Kafka key (the loan id, ADR-0021).
    /// </summary>
    sealed record Message(
        Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload, DateTimeOffset OccurredAt,
        string Topic, string Key);

    /// <summary>Locks unpublished messages, oldest first, skipping those another relay holds; per aggregate in order.</summary>
    IReadOnlyList<Message> LockBatch(int limit);

    void MarkPublished(Guid id);

    /// <summary>Counts a failed attempt to send.</summary>
    void RecordFailure(Guid id);

    /// <summary>Deletes published messages whose publication is older than <paramref name="cutoff"/>; returns how many.</summary>
    int DeletePublishedBefore(DateTimeOffset cutoff);
}
