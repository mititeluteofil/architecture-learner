namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>
/// The inbox table as the command consumer needs it. Only the persistence adapter may use Npgsql, so the host
/// plugs <c>PostgresInbox</c> in here.
/// </summary>
public interface ICommandInbox
{
    /// <summary>Records the message id in the current transaction; false if it was already processed.</summary>
    bool FirstDelivery(Guid messageId);
}
