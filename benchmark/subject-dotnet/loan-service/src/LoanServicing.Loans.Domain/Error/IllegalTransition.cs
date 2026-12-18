namespace LoanServicing.Loans.Domain.Error;

public sealed class IllegalTransition : DomainException
{
    public IllegalTransition(string from, string to) : base("illegal-transition", $"Illegal transition: {from} -> {to}")
    {
        From = from;
        To = to;
    }

    public string From { get; }

    public string To { get; }
}
