namespace LoanServicing.LoanService.Domain.Error;

/// <summary>An amount breaks a monetary rule (too many decimals, non-positive, overpayment).</summary>
public sealed class InvalidAmount : DomainException
{
    public const string ErrorCode = "invalid-amount";

    public InvalidAmount(string message) : base(message)
    {
    }

    public override string Code => ErrorCode;
}
