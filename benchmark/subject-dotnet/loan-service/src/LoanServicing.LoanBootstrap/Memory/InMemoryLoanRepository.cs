using System.Collections.Concurrent;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanBootstrap.Memory;

/// <summary>Thread-safe; stores and returns copies, so callers never share a mutable aggregate. Replaced by SQL in P5.</summary>
public sealed class InMemoryLoanRepository : ILoanRepository
{
    private readonly ConcurrentDictionary<LoanId, Loan> _stored = new();

    public Loan? FindById(LoanId id) => _stored.TryGetValue(id, out Loan? loan) ? Copy(loan) : null;

    public void Save(Loan loan) => _stored[loan.Id] = Copy(loan);

    private static Loan Copy(Loan loan) =>
        Loan.Restore(loan.Id, loan.Borrower, loan.Principal, loan.Rate, loan.Term, loan.Schedule, loan.State, loan.Version);
}
