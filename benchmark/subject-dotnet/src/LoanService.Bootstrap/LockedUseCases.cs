using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Bootstrap;

/// <summary>
/// Runs every use case under one shared lock. The in-memory adapters are not thread-safe;
/// P5's transactions replace this.
/// </summary>
internal sealed class LockedUseCases(
    IOriginateLoan originate,
    IGetLoan get,
    IActivateLoan activate,
    IApplyPayment applyPayment,
    ICloseLoan close,
    IEvaluateDelinquency evaluate)
    : IOriginateLoan, IGetLoan, IActivateLoan, IApplyPayment, ICloseLoan, IEvaluateDelinquency
{
    private readonly Lock _lock = new();

    Loan IOriginateLoan.Handle(IOriginateLoan.Command command) => Locked(() => originate.Handle(command));

    Loan IGetLoan.Handle(IGetLoan.Command command) => Locked(() => get.Handle(command));

    Loan IActivateLoan.Handle(IActivateLoan.Command command) => Locked(() => activate.Handle(command));

    PaymentApplication IApplyPayment.Handle(IApplyPayment.Command command) => Locked(() => applyPayment.Handle(command));

    Loan ICloseLoan.Handle(ICloseLoan.Command command) => Locked(() => close.Handle(command));

    Loan IEvaluateDelinquency.Handle(IEvaluateDelinquency.Command command) => Locked(() => evaluate.Handle(command));

    private T Locked<T>(Func<T> action)
    {
        lock (_lock)
        {
            return action();
        }
    }
}
