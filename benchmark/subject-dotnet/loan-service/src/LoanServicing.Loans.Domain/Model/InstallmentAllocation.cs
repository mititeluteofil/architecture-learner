namespace LoanServicing.Loans.Domain.Model;

/// <summary>What one payment paid on one installment.</summary>
public sealed record InstallmentAllocation
{
    public InstallmentAllocation(int installmentNumber, Money interest, Money principal)
    {
        ArgumentNullException.ThrowIfNull(interest);
        ArgumentNullException.ThrowIfNull(principal);
        InstallmentNumber = installmentNumber;
        Interest = interest;
        Principal = principal;
    }

    public int InstallmentNumber { get; }

    public Money Interest { get; }

    public Money Principal { get; }
}
