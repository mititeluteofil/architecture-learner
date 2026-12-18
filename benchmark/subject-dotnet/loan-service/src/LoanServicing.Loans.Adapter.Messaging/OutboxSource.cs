namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>One outbox row as the relay sees it. <c>Payload</c> and <c>Headers</c> are JSON text.</summary>
public sealed record OutboxMessage(Guid Id, string AggregateType, Guid AggregateId, string EventType, string Payload,
    string Headers, DateTimeOffset OccurredAt, int Attempts);

/// <summary>
/// The outbox as the relay needs it. The relay may not read the table itself (only the persistence adapter may
/// use Npgsql), so the host plugs the Postgres store in here.
/// </summary>
public interface IOutboxSource
{
    /// <summary>
    /// In one transaction: hands up to <paramref name="limit"/> unpublished messages to the handler, oldest first.
    /// A message is marked published after the handler returns; if it throws, that message's attempts is
    /// incremented and the batch stops. Returns the number published.
    /// </summary>
    int RelayBatch(int limit, Action<OutboxMessage> handler);

    /// <summary>Deletes published messages older than the cutoff; returns how many.</summary>
    int DeletePublishedBefore(DateTimeOffset cutoff);
}
