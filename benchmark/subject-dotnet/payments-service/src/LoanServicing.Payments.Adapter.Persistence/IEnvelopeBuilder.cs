using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Event;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary>
/// What <see cref="OutboxWriter"/> needs to turn a message into an outbox row. Adapters may not depend on each other,
/// so the messaging adapter's serializer is plugged in by the host.
/// </summary>
public interface IEnvelopeBuilder
{
    /// <summary>The command's envelope id is its command id, so a resend is the same message to loan-service.</summary>
    Built ApplyPaymentToLoan(ISagaMessages.ApplyPaymentToLoan command, DateTimeOffset now);

    Built Event(PaymentEvent paymentEvent, Guid messageId, DateTimeOffset now);

    /// <summary>A complete envelope plus where it goes.</summary>
    sealed record Built(string Topic, string Key, string Type, string EnvelopeJson, string HeadersJson);
}
