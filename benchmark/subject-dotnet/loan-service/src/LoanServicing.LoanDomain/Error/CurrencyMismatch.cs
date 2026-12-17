namespace LoanServicing.LoanDomain.Error;

public sealed class CurrencyMismatch : DomainException
{
    public CurrencyMismatch(string message) : base(message)
    {
    }

    public override string Code => "currency-mismatch";
}
