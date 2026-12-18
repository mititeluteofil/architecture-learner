using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Service;

public sealed class OriginateLoanService(ILoanRepository loans, ILoanEventPublisher publisher) : IOriginateLoan
{
    public LoanId Originate(IOriginateLoan.Command command)
    {
        var loan = Loan.Originate(LoanId.NewId(), command.Borrower, command.Principal, command.Rate,
            command.Term, command.FirstDue);
        loans.Save(loan);
        publisher.Publish(loan.PullEvents());
        return loan.Id;
    }
}
