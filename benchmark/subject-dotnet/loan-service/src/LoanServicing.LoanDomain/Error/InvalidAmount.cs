namespace LoanServicing.LoanDomain.Error;

public sealed class InvalidAmount : DomainException
{
    public InvalidAmount(string message) : base(message)
    {
    }

    public override string Code => "invalid-amount";

    public override T Match<T>(
        Func<LoanNotFound, T> loanNotFound,
        Func<IllegalTransition, T> illegalTransition,
        Func<CurrencyMismatch, T> currencyMismatch,
        Func<InvalidAmount, T> invalidAmount) => invalidAmount(this);
}
