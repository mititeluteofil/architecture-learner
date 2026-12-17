using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Service;

public sealed class GetLoanService : IGetLoan
{
    private readonly ILoanRepository _repository;

    public GetLoanService(ILoanRepository repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        _repository = repository;
    }

    public Loan Handle(IGetLoan.Command command) =>
        _repository.FindById(command.LoanId) ?? throw new LoanNotFound(command.LoanId.Value);
}
