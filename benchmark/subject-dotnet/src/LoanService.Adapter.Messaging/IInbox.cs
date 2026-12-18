namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Consumer-side deduplication (ADR-0024). Bootstrap implements it over the persistence adapter's <c>inbox</c>
/// table. It must be called inside the transaction of the work it guards.
/// </summary>
public interface IInbox
{
    /// <summary>Records the message id; <c>false</c> means it was processed before and must be skipped.</summary>
    bool FirstDelivery(Guid messageId);
}
