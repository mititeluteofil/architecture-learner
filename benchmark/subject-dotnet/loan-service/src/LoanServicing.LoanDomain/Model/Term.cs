namespace LoanServicing.LoanDomain.Model;

/// <summary>Loan term in months, 1 to 360.</summary>
public sealed record Term
{
    public const int MaxMonths = 360;

    public Term(int months)
    {
        if (months is < 1 or > MaxMonths)
        {
            throw new ArgumentException("Term must be between 1 and " + MaxMonths + " months but was " + months);
        }

        Months = months;
    }

    public int Months { get; }

    public override string ToString() => "Term[months=" + Months + "]";
}
