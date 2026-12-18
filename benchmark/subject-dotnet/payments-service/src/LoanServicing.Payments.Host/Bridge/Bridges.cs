using LoanServicing.Payments.Adapter.Messaging;
using LoanServicing.Payments.Adapter.Persistence;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Event;

namespace LoanServicing.Payments.Host.Bridge;

// Adapters may not depend on each other (ADR-0012), so each declares the small interface it needs and this
// namespace is the only place that connects them.

/// <summary>Lets the persistence adapter's outbox writer use the messaging adapter's envelope builder.</summary>
public sealed class EnvelopeBuilderBridge(PaymentsEnvelopes envelopes) : IEnvelopeBuilder
{
    public IEnvelopeBuilder.Built ApplyPaymentToLoan(ISagaMessages.ApplyPaymentToLoan command, DateTimeOffset now) =>
        Built(envelopes.ApplyPaymentToLoan(command, now));

    public IEnvelopeBuilder.Built Event(PaymentEvent paymentEvent, Guid messageId, DateTimeOffset now) =>
        Built(envelopes.Event(paymentEvent, messageId, now));

    private static IEnvelopeBuilder.Built Built(PaymentsEnvelopes.Outgoing outgoing) =>
        new(outgoing.Topic, outgoing.Key, outgoing.Type, outgoing.EnvelopeJson, outgoing.HeadersJson);
}

/// <summary>Presents the persistence adapter's outbox as the messaging adapter's <see cref="IOutboxSource"/>.</summary>
public sealed class PostgresOutboxSource(PostgresOutbox outbox) : IOutboxSource
{
    public int RelayBatch(int limit, Action<OutboxMessage> handler) =>
        outbox.RelayBatch(limit, row => handler(new OutboxMessage(row.Id, row.Topic, row.MessageKey, row.EventType,
            row.Envelope, row.Headers, row.OccurredAt, row.Attempts)));
}

/// <summary>Lets the listeners use the persistence adapter's inbox table.</summary>
public sealed class PostgresPaymentsInbox(PostgresInbox inbox) : IPaymentsInbox
{
    public bool FirstDelivery(Guid messageId) => inbox.FirstDelivery(messageId);
}

/// <summary>Runs the listeners' work inside the persistence adapter's transaction.</summary>
public sealed class TransactionTemplateRunner(TransactionTemplate transaction) : ITransactionRunner
{
    public void Execute(Action work) => transaction.Execute(work);
}

/// <summary>Runs the use cases' units of work inside the persistence adapter's transaction (ADR-0011).</summary>
public sealed class TransactionTemplateUnitOfWork(TransactionTemplate transaction) : IUnitOfWork
{
    public T InTransaction<T>(Func<T> work) => transaction.Execute(work);
}
