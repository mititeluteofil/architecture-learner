namespace LoanServicing.LoanApplication.Port.Out;

/// <summary>
/// The consumer side of at-least-once delivery (ADR-0024). The mark is written in the same transaction as the work it
/// guards, so a duplicate is recognised exactly when the first attempt committed.
/// </summary>
public interface IInbox
{
    /// <summary>Records <paramref name="messageId"/> and returns true, or returns false if it was recorded before.</summary>
    bool FirstTime(Guid messageId);
}
