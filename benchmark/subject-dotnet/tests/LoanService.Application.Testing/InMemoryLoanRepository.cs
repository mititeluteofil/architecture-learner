using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Testing;

public sealed class InMemoryLoanRepository : ILoanRepository
{
    private readonly Dictionary<LoanId, Loan> _loans = [];
    private Exception? _failOnSave;

    public Loan? FindById(LoanId id) => _loans.GetValueOrDefault(id);

    public void Save(Loan loan)
    {
        if (_failOnSave is not null)
        {
            throw _failOnSave;
        }

        _loans[loan.Id] = loan;
    }

    /// <summary>Makes every later <c>Save</c> throw, to test that nothing is published after a failed save.</summary>
    public void FailOnSave(Exception error) => _failOnSave = error;

    public int Size => _loans.Count;
}
