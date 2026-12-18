using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface ICloseLoan
{
    void Close(Command command);

    sealed record Command(LoanId LoanId);
}
