namespace LoanServicing.Loans.Domain.Model;

/// <summary>Loan identity; UUID v7 only (ADR-0002).</summary>
public sealed record LoanId
{
    public LoanId(Guid value)
    {
        if (value.Version != 7)
        {
            throw new ArgumentException($"LoanId must be a UUID v7, got version {value.Version}", nameof(value));
        }

        Value = value;
    }

    public Guid Value { get; }

    public static LoanId NewId() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
