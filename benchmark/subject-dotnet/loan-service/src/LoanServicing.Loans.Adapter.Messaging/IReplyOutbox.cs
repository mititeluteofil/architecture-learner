namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>Where replies are written, in the caller's transaction. The host plugs the Postgres outbox in here.</summary>
public interface IReplyOutbox
{
    void Append(Guid aggregateId, string eventType, string payloadJson, string headersJson);
}
