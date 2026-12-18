using LoanServicing.Loans.Domain.Event;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// What <see cref="OutboxWriter"/> needs to turn an event into an outbox row. Adapters may not depend on each
/// other, so the messaging adapter's serializer is plugged in by the host.
/// </summary>
public interface IOutboxEventSerializer
{
    Serialized Serialize(LoanEvent loanEvent);

    /// <summary>Event type, and the JSON text of the payload and headers columns.</summary>
    sealed record Serialized(string EventType, string PayloadJson, string HeadersJson);
}
