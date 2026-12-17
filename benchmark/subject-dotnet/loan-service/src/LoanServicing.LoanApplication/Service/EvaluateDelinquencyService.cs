using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanApplication.Service;

/// <summary>Evaluates one loan per command: the repository has no "find all" (ADR-0010).</summary>
public sealed class EvaluateDelinquencyService : IEvaluateDelinquency
{
    private readonly ILoanRepository _repository;
    private readonly ILoanEventPublisher _publisher;
    private readonly TimeProvider _clock;
    private readonly DelinquencyPolicy _policy;

    public EvaluateDelinquencyService(ILoanRepository repository, ILoanEventPublisher publisher, TimeProvider clock, DelinquencyPolicy policy)
    {
        _repository = repository;
        _publisher = publisher;
        _clock = clock;
        _policy = policy;
    }

    public Loan Execute(IEvaluateDelinquency.Command command)
    {
        Loan loan = LoanLookup.Load(_repository, command.LoanId);
        loan.EvaluateDelinquency(_clock.Today(), _policy);
        _repository.Save(loan);
        _publisher.Publish(loan.PullEvents());
        return loan;
    }
}
