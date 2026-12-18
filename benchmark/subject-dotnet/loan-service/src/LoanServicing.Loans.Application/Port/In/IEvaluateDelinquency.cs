using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface IEvaluateDelinquency
{
    void Evaluate(Command command);

    sealed record Command(LoanId LoanId);
}
