namespace LoanServicing.LoanDomain.Model;

/// <summary>Loan identity: a UUID version 7 only (ADR-0002).</summary>
public sealed record LoanId
{
    public LoanId(Guid value)
    {
        if (value.Version != 7)
        {
            throw new ArgumentException("LoanId must be a UUID v7 but was v" + value.Version);
        }

        Value = value;
    }

    public Guid Value { get; }

    public static LoanId NewId() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
