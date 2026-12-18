using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Host.Transactional;

// Each command runs in one transaction owned here, not in the domain or the services (ADR-0011): the repository
// save and the outbox insert commit together or not at all (ADR-0020). GetLoan only reads and is not wrapped.

public sealed class TransactionalOriginateLoan(IOriginateLoan inner, TransactionTemplate tx) : IOriginateLoan
{
    public LoanId Originate(IOriginateLoan.Command command) => tx.Execute(() => inner.Originate(command));
}

public sealed class TransactionalActivateLoan(IActivateLoan inner, TransactionTemplate tx) : IActivateLoan
{
    public void Activate(IActivateLoan.Command command) => tx.Execute(() => inner.Activate(command));
}

public sealed class TransactionalApplyPayment(IApplyPayment inner, TransactionTemplate tx) : IApplyPayment
{
    public PaymentApplication Apply(IApplyPayment.Command command) => tx.Execute(() => inner.Apply(command));
}

public sealed class TransactionalCloseLoan(ICloseLoan inner, TransactionTemplate tx) : ICloseLoan
{
    public void Close(ICloseLoan.Command command) => tx.Execute(() => inner.Close(command));
}

public sealed class TransactionalEvaluateDelinquency(IEvaluateDelinquency inner, TransactionTemplate tx)
    : IEvaluateDelinquency
{
    public void Evaluate(IEvaluateDelinquency.Command command) => tx.Execute(() => inner.Evaluate(command));
}
