using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Port.In;

public interface IGetLoan
{
    Loan Get(Query query);

    sealed record Query(LoanId LoanId);
}
