using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;

namespace LoanServicing.Loans.Application.Service;

public sealed class CloseLoanService(ILoanRepository loans, ILoanEventPublisher publisher, TimeProvider clock)
    : ICloseLoan
{
    public void Close(ICloseLoan.Command command)
    {
        var loan = loans.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.ToString());
        loan.Close(clock.Today());
        loans.Save(loan);
        publisher.Publish(loan.PullEvents());
    }
}
