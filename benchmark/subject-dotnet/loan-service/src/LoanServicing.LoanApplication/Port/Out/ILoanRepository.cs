using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Port.Out;

public interface ILoanRepository
{
    Loan? FindById(LoanId id);

    void Save(Loan loan);
}
