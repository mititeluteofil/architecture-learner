using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Application.Service;

public sealed class CloseLoanService : ICloseLoan
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly TimeProvider _timeProvider;

    public CloseLoanService(ILoanRepository repository, ILoanEventPublisher publisher, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _repository = repository;
        _publisher = publisher;
        _timeProvider = timeProvider;
    }

    public Loan Handle(ICloseLoan.Command command)
    {
        var loan = _repository.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.Value);
        loan.Close(Today());
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }

    private DateOnly Today() => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
}
