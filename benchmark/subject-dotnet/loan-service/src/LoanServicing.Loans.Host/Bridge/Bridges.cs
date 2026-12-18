using LoanServicing.Loans.Adapter.Messaging;
using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Host.Bridge;

// Adapters may not depend on each other (ADR-0012), so each declares the small interface it needs and this
// namespace is the only place that connects them.

/// <summary>Lets the persistence adapter's outbox writer use the messaging adapter's envelope serializer.</summary>
public sealed class EnvelopeOutboxEventSerializer(EventEnvelopeSerializer envelopes) : IOutboxEventSerializer
{
    public IOutboxEventSerializer.Serialized Serialize(LoanEvent loanEvent) =>
        new(envelopes.EventType(loanEvent), envelopes.Data(loanEvent), envelopes.Headers(loanEvent));
}

/// <summary>Presents the persistence adapter's outbox store as the messaging adapter's <see cref="IOutboxSource"/>.</summary>
public sealed class PostgresOutboxSource(PostgresOutboxStore store) : IOutboxSource
{
    public int RelayBatch(int limit, Action<OutboxMessage> handler) =>
        store.RelayBatch(limit, row => handler(new OutboxMessage(row.Id, row.AggregateType, row.AggregateId,
            row.EventType, row.Payload, row.Headers, row.OccurredAt, row.Attempts)));

    public int DeletePublishedBefore(DateTimeOffset cutoff) => store.DeletePublishedBefore(cutoff);
}

/// <summary>Runs the web adapter's idempotent requests inside the persistence adapter's transaction.</summary>
public sealed class TransactionTemplateWrapper(TransactionTemplate transaction) : ITransactionWrapper
{
    public T InTransaction<T>(Func<T> work) => transaction.Execute(work);
}

/// <summary>Lets the command consumer use the persistence adapter's inbox table.</summary>
public sealed class PostgresCommandInbox(PostgresInbox inbox) : ICommandInbox
{
    public bool FirstDelivery(Guid messageId) => inbox.FirstDelivery(messageId);
}

/// <summary>Writes the command consumer's replies into the outbox table, in the caller's transaction.</summary>
public sealed class PostgresReplyOutbox(PostgresOutboxStore store, TimeProvider clock) : IReplyOutbox
{
    public void Append(Guid aggregateId, string eventType, string payloadJson, string headersJson) =>
        store.Append(Guid.NewGuid(), "Loan", aggregateId, eventType, payloadJson, headersJson, clock.GetUtcNow());
}

/// <summary>Runs the command consumer's work inside the persistence adapter's transaction.</summary>
public sealed class TransactionTemplateRunner(TransactionTemplate transaction) : ITransactionRunner
{
    public void Execute(Action work) => transaction.Execute(work);
}
