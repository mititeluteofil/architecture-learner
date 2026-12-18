namespace LoanServicing.LoanDomain.Error;

public sealed class LoanNotFound : DomainException
{
    public LoanNotFound(string message) : base(message)
    {
    }

    public override string Code => "loan-not-found";

    public override T Match<T>(
        Func<LoanNotFound, T> loanNotFound,
        Func<IllegalTransition, T> illegalTransition,
        Func<CurrencyMismatch, T> currencyMismatch,
        Func<InvalidAmount, T> invalidAmount) => loanNotFound(this);
}
