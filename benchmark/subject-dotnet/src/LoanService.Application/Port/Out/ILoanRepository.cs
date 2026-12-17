using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Port.Out;

public interface ILoanRepository
{
    Loan? FindById(LoanId id);

    void Save(Loan loan);
}
