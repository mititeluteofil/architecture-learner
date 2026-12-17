using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Application.Service;

public sealed class EvaluateDelinquencyService : IEvaluateDelinquency
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly TimeProvider _timeProvider;
    private readonly DelinquencyPolicy _policy;

    public EvaluateDelinquencyService(ILoanRepository repository, ILoanEventPublisher publisher, TimeProvider timeProvider, DelinquencyPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);
        _repository = repository;
        _publisher = publisher;
        _timeProvider = timeProvider;
        _policy = policy;
    }

    public Loan Handle(IEvaluateDelinquency.Command command)
    {
        var loan = _repository.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.Value);
        loan.EvaluateDelinquency(Today(), _policy);
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }

    private DateOnly Today() => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
}
