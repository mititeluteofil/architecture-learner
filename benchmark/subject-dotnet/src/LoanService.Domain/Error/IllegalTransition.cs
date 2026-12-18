namespace LoanServicing.LoanService.Domain.Error;

/// <summary>A command is not allowed from the loan's current state (ADR-0003).</summary>
public sealed class IllegalTransition : DomainException
{
    public const string ErrorCode = "illegal-transition";

    public string From { get; }

    public string To { get; }

    public IllegalTransition(string from, string to)
        : base($"Illegal transition from {from} to {to}")
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        From = from;
        To = to;
    }

    public override string Code => ErrorCode;
}
