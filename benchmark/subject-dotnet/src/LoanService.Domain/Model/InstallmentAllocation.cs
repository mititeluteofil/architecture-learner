namespace LoanServicing.LoanService.Domain.Model;

/// <summary>What one payment settled on one installment.</summary>
public sealed record InstallmentAllocation
{
    public int InstallmentNumber { get; }

    public Money Interest { get; }

    public Money Principal { get; }

    public InstallmentAllocation(int installmentNumber, Money interest, Money principal)
    {
        ArgumentNullException.ThrowIfNull(interest);
        ArgumentNullException.ThrowIfNull(principal);
        InstallmentNumber = installmentNumber;
        Interest = interest;
        Principal = principal;
    }
}
