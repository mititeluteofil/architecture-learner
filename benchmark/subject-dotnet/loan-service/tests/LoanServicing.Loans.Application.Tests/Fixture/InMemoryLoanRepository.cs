using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Application.Tests.Fixture;

public sealed class InMemoryLoanRepository : ILoanRepository
{
    private readonly Dictionary<LoanId, Loan> _loans = [];

    public Loan? FindById(LoanId id) => _loans.GetValueOrDefault(id);

    public void Save(Loan loan) => _loans[loan.Id] = loan;
}
