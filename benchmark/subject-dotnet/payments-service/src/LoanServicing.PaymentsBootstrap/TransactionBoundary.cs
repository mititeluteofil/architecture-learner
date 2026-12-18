using LoanServicing.PaymentsAdapterPersistence;
using LoanServicing.PaymentsApplication.Port.Out;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// Runs work in one database transaction, so the use-case services stay free of framework code (ADR-0012). The saga's
/// new state, the payment, the refund and the outbox rows of ADR-0020 commit or roll back together here. It joins a
/// transaction that is already open, such as the idempotency store's. It is also the <see cref="IUnitOfWork"/> of the
/// sweepers, which need one transaction per saga.
/// </summary>
public sealed class TransactionBoundary : IUnitOfWork
{
    private readonly ITransactionRunner _transactions;

    public TransactionBoundary(ITransactionRunner transactions)
    {
        _transactions = transactions;
    }

    public T Required<T>(Func<T> work) => _transactions.Execute(work);

    public T InTransaction<T>(Func<T> work) => _transactions.Execute(work);
}
