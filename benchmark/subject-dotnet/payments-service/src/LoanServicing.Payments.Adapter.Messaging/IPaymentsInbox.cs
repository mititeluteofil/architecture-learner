namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// The inbox table as the consumers need it. Only the persistence adapter may use Npgsql, so the host plugs its
/// Postgres inbox in here.
/// </summary>
public interface IPaymentsInbox
{
    /// <summary>Records the message id in the current transaction; false if it was already processed.</summary>
    bool FirstDelivery(Guid messageId);
}
