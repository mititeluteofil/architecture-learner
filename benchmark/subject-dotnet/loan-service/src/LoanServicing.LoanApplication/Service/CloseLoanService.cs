using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

public sealed class CloseLoanService : ICloseLoan
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly TimeProvider _clock;

    public CloseLoanService(ILoanRepository repository, ILoanEventPublisher publisher, TimeProvider clock)
    {
        _repository = repository;
        _publisher = publisher;
        _clock = clock;
    }

    public Loan Execute(ICloseLoan.Command command)
    {
        Loan loan = LoanLookup.Load(_repository, command.LoanId);
        loan.Close(_clock.Today());
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }
}
