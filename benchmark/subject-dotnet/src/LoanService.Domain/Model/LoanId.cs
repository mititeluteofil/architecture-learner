namespace LoanServicing.LoanService.Domain.Model;

/// <summary>Loan identity: a UUID version 7 only (ADR-0002).</summary>
public sealed record LoanId
{
    public Guid Value { get; }

    public LoanId(Guid value)
    {
        if (value.Version != 7)
        {
            throw new ArgumentException($"LoanId must be a UUID v7 but was version {value.Version}", nameof(value));
        }

        Value = value;
    }

    /// <summary>Generates a time-ordered v7 id.</summary>
    public static LoanId NewId() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
