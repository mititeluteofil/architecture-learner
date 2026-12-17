namespace LoanServicing.LoanDomain.Error;

public sealed class IllegalTransition : DomainException
{
    public IllegalTransition(string from, string to) : base("Cannot move loan from " + from + " to " + to)
    {
        From = from;
        To = to;
    }

    public string From { get; }

    public string To { get; }

    public override string Code => "illegal-transition";
}
