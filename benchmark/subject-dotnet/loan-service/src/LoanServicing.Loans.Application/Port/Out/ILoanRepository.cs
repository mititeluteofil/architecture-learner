using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.Out;

public interface ILoanRepository
{
    Loan? FindById(LoanId id);

    void Save(Loan loan);
}
