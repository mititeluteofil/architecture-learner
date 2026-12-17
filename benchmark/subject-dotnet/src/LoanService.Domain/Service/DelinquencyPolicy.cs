namespace LoanServicing.LoanService.Domain.Service;

/// <summary>A loan is delinquent once its oldest unpaid installment is at least <c>ThresholdDays</c> overdue.</summary>
public sealed record DelinquencyPolicy
{
    public const int DefaultThresholdDays = 30;

    public int ThresholdDays { get; }

    public DelinquencyPolicy(int thresholdDays)
    {
        if (thresholdDays < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(thresholdDays), thresholdDays, $"thresholdDays must be at least 1 but was {thresholdDays}");
        }

        ThresholdDays = thresholdDays;
    }

    public static DelinquencyPolicy Standard() => new(DefaultThresholdDays);

    public bool IsDelinquent(int daysPastDue) => daysPastDue >= ThresholdDays;
}
