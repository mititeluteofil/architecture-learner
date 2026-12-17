namespace LoanServicing.LoanDomain.Error;

public sealed class InvalidAmount : DomainException
{
    public InvalidAmount(string message) : base(message)
    {
    }

    public override string Code => "invalid-amount";
}
