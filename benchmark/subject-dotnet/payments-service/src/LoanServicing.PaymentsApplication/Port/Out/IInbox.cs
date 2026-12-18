namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>Records messages already handled, in the transaction of the work they guard (ADR-0024).</summary>
public interface IInbox
{
    /// <summary>Records <paramref name="messageId"/> and returns true, or returns false if it was recorded before.</summary>
    bool FirstTime(Guid messageId);
}
