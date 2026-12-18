namespace LoanServicing.LoanDomain.Model;

/// <summary>The part of a payment that went to one installment.</summary>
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

    public override string ToString() =>
        "InstallmentAllocation[installmentNumber=" + InstallmentNumber + ", interest=" + Interest + ", principal=" + Principal + "]";
}
