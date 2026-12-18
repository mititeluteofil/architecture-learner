using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

public sealed class OriginateLoanService : IOriginateLoan
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;

    public OriginateLoanService(ILoanRepository repository, ILoanEventPublisher publisher)
    {
        _repository = repository;
        _publisher = publisher;
    }

    public Loan Execute(IOriginateLoan.Command command)
    {
        Loan loan = Loan.Originate(LoanId.NewId(), command.Borrower, command.Principal, command.Rate, command.Term, command.FirstDue);
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }
}
