using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

/// <summary>Shared by the services: load a loan or fail with <see cref="LoanNotFound"/>.</summary>
internal static class LoanLookup
{
    internal static Loan Load(ILoanRepository repository, LoanId id) =>
        repository.FindById(id) ?? throw new LoanNotFound("Loan " + id + " not found");
}
