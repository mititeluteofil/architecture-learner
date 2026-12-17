using LoanServicing.LoanService.Adapter.Persistence;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Bootstrap;

/// <summary>
/// Runs each command use case in one transaction (ADR-0011): the repository save and the outbox insert commit or
/// roll back together (ADR-0020). Reads run read-only at REPEATABLE READ, because loading a loan is two queries
/// and must see one snapshot. Counterpart of Java's <c>TransactionTemplate</c> around each use case bean.
/// </summary>
internal sealed class TransactionalUseCases(
    LoanDatabase db,
    IOriginateLoan originate,
    IGetLoan get,
    IActivateLoan activate,
    IApplyPayment applyPayment,
    ICloseLoan close,
    IEvaluateDelinquency evaluate)
    : IOriginateLoan, IGetLoan, IActivateLoan, IApplyPayment, ICloseLoan, IEvaluateDelinquency
{
    Loan IOriginateLoan.Handle(IOriginateLoan.Command command) => db.InTransaction(() => originate.Handle(command));

    Loan IGetLoan.Handle(IGetLoan.Command command) => db.InReadOnlyTransaction(() => get.Handle(command));

    Loan IActivateLoan.Handle(IActivateLoan.Command command) => db.InTransaction(() => activate.Handle(command));

    PaymentApplication IApplyPayment.Handle(IApplyPayment.Command command) =>
        db.InTransaction(() => applyPayment.Handle(command));

    Loan ICloseLoan.Handle(ICloseLoan.Command command) => db.InTransaction(() => close.Handle(command));

    Loan IEvaluateDelinquency.Handle(IEvaluateDelinquency.Command command) =>
        db.InTransaction(() => evaluate.Handle(command));
}
