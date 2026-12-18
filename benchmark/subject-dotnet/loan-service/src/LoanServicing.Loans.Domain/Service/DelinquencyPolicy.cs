namespace LoanServicing.Loans.Domain.Service;

/// <summary>A loan is delinquent once its oldest unsettled installment is at least ThresholdDays past due.</summary>
public sealed record DelinquencyPolicy
{
    public DelinquencyPolicy(int thresholdDays)
    {
        if (thresholdDays < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(thresholdDays), thresholdDays,
                $"Threshold must be at least 1 day, got {thresholdDays}");
        }

        ThresholdDays = thresholdDays;
    }

    public static DelinquencyPolicy Standard { get; } = new(30);

    public int ThresholdDays { get; }

    public bool IsDelinquent(long daysPastDue) => daysPastDue >= ThresholdDays;
}
