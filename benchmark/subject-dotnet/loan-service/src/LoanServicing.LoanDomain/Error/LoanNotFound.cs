namespace LoanServicing.LoanDomain.Error;

public sealed class LoanNotFound : DomainException
{
    public LoanNotFound(string message) : base(message)
    {
    }

    public override string Code => "loan-not-found";
}
