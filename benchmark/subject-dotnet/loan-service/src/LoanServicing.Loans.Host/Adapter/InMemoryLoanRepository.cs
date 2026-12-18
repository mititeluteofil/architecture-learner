using System.Collections.Concurrent;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Host.Adapter;

/// <summary>Thread-safe in-memory repository until the database adapter arrives in P5.</summary>
public sealed class InMemoryLoanRepository : ILoanRepository
{
    private readonly ConcurrentDictionary<LoanId, Loan> _loans = new();

    public Loan? FindById(LoanId id) => _loans.GetValueOrDefault(id);

    public void Save(Loan loan) => _loans[loan.Id] = loan;
}
