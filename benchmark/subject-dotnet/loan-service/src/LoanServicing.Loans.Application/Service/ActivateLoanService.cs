using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;

namespace LoanServicing.Loans.Application.Service;

public sealed class ActivateLoanService(ILoanRepository loans, ILoanEventPublisher publisher, TimeProvider clock)
    : IActivateLoan
{
    public void Activate(IActivateLoan.Command command)
    {
        var loan = loans.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.ToString());
        loan.Activate(clock.Today());
        loans.Save(loan);
        publisher.Publish(loan.PullEvents());
    }
}
