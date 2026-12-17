using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

public sealed class GetLoanService : IGetLoan
{
    private readonly ILoanRepository _repository;

    public GetLoanService(ILoanRepository repository)
    {
        _repository = repository;
    }

    public Loan Execute(IGetLoan.Command command) => LoanLookup.Load(_repository, command.LoanId);
}
