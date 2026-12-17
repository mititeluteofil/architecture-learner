using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.In;

public interface IGetLoan
{
    Loan Handle(Command command);

    sealed record Command(LoanId LoanId);
}
