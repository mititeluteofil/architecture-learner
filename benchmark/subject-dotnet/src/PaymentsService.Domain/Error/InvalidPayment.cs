namespace LoanServicing.PaymentsService.Domain.Error;

/// <summary>A payment or an amount breaks a rule: not positive, too many decimals, unknown currency.</summary>
public sealed class InvalidPayment : PaymentsException
{
    public const string ErrorCode = "invalid-amount";

    public InvalidPayment(string message) : base(message)
    {
    }

    public override string Code => ErrorCode;
}
