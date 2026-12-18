namespace LoanServicing.LoanApplication.Port.Out;

/// <summary>
/// The relay's view of the transactional outbox (ADR-0020), so the messaging adapter needs no database access.
/// Rows are written by <see cref="ILoanEventPublisher"/>, never through this port.
/// </summary>
public interface IOutboxStore
{
    /// <summary>
    /// Locks up to <paramref name="limit"/> unpublished messages (skipping rows another relay holds), hands them to
    /// <paramref name="handler"/> in order and commits what the handler reported. If the handler throws, nothing is
    /// committed. A loan's message is never offered while an earlier unpublished message of that loan is held
    /// elsewhere, so replicas cannot overtake each other.
    /// </summary>
    void RelayBatch(int limit, BatchHandler handler);

    /// <summary>Deletes messages published before <paramref name="cutoff"/>; returns how many.</summary>
    int DeletePublishedBefore(DateTimeOffset cutoff);

    delegate void BatchHandler(IReadOnlyList<OutboxMessage> messages, IOutcomes outcomes);

    interface IOutcomes
    {
        void Published(Guid messageId);

        /// <summary>Counts one more failed attempt.</summary>
        void Failed(Guid messageId);
    }

    /// <summary><c>Payload</c> is the event's <c>data</c> as JSON; <c>EventType</c> looks like <c>loan.PaymentApplied.v1</c>.</summary>
    sealed record OutboxMessage(Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload, DateTimeOffset OccurredAt, int Attempts);
}
