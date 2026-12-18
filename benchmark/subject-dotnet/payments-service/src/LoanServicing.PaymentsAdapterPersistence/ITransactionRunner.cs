namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// Runs work in one database transaction, without exposing any database type: the bootstrap wraps each use case in it
/// (ADR-0012). It joins a transaction that is already open.
/// </summary>
public interface ITransactionRunner
{
    T Execute<T>(Func<T> work);

    void Execute(Action work);
}
