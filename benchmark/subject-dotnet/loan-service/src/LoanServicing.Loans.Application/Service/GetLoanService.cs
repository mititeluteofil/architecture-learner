using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Service;

public sealed class GetLoanService(ILoanRepository loans) : IGetLoan
{
    public Loan Get(IGetLoan.Query query) =>
        loans.FindById(query.LoanId) ?? throw new LoanNotFound(query.LoanId.ToString());
}
