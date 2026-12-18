using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface IActivateLoan
{
    void Activate(Command command);

    sealed record Command(LoanId LoanId);
}
