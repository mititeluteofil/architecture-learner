namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// Runs work in one database transaction. The messaging adapter may not reference the persistence adapter, so the
/// host plugs its <c>TransactionTemplate</c> in here.
/// </summary>
public interface ITransactionRunner
{
    void Execute(Action work);
}
