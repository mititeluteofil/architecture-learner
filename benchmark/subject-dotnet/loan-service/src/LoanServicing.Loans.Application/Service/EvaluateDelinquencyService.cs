using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Service;

namespace LoanServicing.Loans.Application.Service;

public sealed class EvaluateDelinquencyService(
    ILoanRepository loans, ILoanEventPublisher publisher, TimeProvider clock, DelinquencyPolicy policy)
    : IEvaluateDelinquency
{
    public void Evaluate(IEvaluateDelinquency.Command command)
    {
        var loan = loans.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.ToString());
        loan.EvaluateDelinquency(clock.Today(), policy);
        loans.Save(loan);
        publisher.Publish(loan.PullEvents());
    }
}
