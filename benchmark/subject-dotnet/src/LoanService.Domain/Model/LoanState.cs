namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Loan lifecycle state with its data (ADR-0006). Closed to the five states in this assembly
/// as far as C# allows (private protected constructor, sealed subtypes).
/// </summary>
public abstract record LoanState
{
    private protected LoanState()
    {
    }

    /// <summary>State name used in error reporting.</summary>
    public string StateName => GetType().Name;
}
