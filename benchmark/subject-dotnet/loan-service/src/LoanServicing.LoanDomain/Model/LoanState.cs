namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Loan lifecycle state with its data (ADR-0003, ADR-0006). The set is closed: other assemblies cannot add
/// states, and <see cref="Match{T}"/> names every state, so a sixth state breaks the build.
/// </summary>
public abstract record LoanState
{
    private protected LoanState()
    {
    }

    /// <summary>Upper-case state name used in error messages (e.g. PAID_IN_FULL).</summary>
    internal abstract string Name { get; }

    public abstract T Match<T>(
        Func<Draft, T> draft,
        Func<Active, T> active,
        Func<Delinquent, T> delinquent,
        Func<PaidInFull, T> paidInFull,
        Func<Closed, T> closed);

    internal static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
