using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Tests.Testing;

/// <summary>Stores and returns copies, so a command that forgets to <c>Save</c> is caught by a test.</summary>
public sealed class InMemoryLoanRepository : ILoanRepository
{
    private readonly Dictionary<LoanId, Loan> _stored = [];

    public int Size => _stored.Count;

    public Loan? FindById(LoanId id) => _stored.TryGetValue(id, out Loan? loan) ? Copy(loan) : null;

    public void Save(Loan loan) => _stored[loan.Id] = Copy(loan);

    private static Loan Copy(Loan loan) =>
        Loan.Restore(loan.Id, loan.Borrower, loan.Principal, loan.Rate, loan.Term, loan.Schedule, loan.State, loan.Version);
}
