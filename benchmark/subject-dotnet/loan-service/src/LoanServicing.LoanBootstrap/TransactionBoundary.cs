using LoanServicing.LoanAdapterPersistence;

namespace LoanServicing.LoanBootstrap;

/// <summary>
/// Runs one use case in one database transaction, so the use-case services stay free of framework code (ADR-0012). The
/// loan save and the outbox insert of ADR-0020 commit or roll back together here. It joins a transaction that is already
/// open, such as the idempotency store's, so the stored response shares the fate of the use case.
/// </summary>
public sealed class TransactionBoundary
{
    private readonly ITransactionRunner _transactions;

    public TransactionBoundary(ITransactionRunner transactions)
    {
        _transactions = transactions;
    }

    public T Required<T>(Func<T> work) => _transactions.Execute(work);
}
