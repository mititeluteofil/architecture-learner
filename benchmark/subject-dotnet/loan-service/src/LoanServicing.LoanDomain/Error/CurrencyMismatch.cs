namespace LoanServicing.LoanDomain.Error;

public sealed class CurrencyMismatch : DomainException
{
    public CurrencyMismatch(string message) : base(message)
    {
    }

    public override string Code => "currency-mismatch";

    public override T Match<T>(
        Func<LoanNotFound, T> loanNotFound,
        Func<IllegalTransition, T> illegalTransition,
        Func<CurrencyMismatch, T> currencyMismatch,
        Func<InvalidAmount, T> invalidAmount) => currencyMismatch(this);
}
