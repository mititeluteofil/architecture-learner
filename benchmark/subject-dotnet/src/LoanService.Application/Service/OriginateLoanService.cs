using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Service;

public sealed class OriginateLoanService : IOriginateLoan
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;

    public OriginateLoanService(ILoanRepository repository, ILoanEventPublisher publisher)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(publisher);
        _repository = repository;
        _publisher = publisher;
    }

    public Loan Handle(IOriginateLoan.Command command)
    {
        var loan = Loan.Originate(
            LoanId.NewId(), command.Borrower, command.Principal, command.Rate, command.Term, command.FirstDue);
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }
}
