using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.In;

public interface IEvaluateDelinquency
{
    Loan Handle(Command command);

    sealed record Command(LoanId LoanId);
}
