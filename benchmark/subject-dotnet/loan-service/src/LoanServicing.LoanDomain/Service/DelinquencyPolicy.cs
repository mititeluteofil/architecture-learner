namespace LoanServicing.LoanDomain.Service;

/// <summary>A loan is delinquent once its oldest unsettled installment is at least <c>ThresholdDays</c> past due.</summary>
public sealed record DelinquencyPolicy
{
    public const int DefaultThresholdDays = 30;

    public DelinquencyPolicy(int thresholdDays)
    {
        if (thresholdDays < 1)
        {
            throw new ArgumentException("thresholdDays must be at least 1");
        }

        ThresholdDays = thresholdDays;
    }

    public int ThresholdDays { get; }

    public static DelinquencyPolicy Standard() => new(DefaultThresholdDays);

    /// <summary>Inclusive: exactly <c>ThresholdDays</c> past due is delinquent.</summary>
    public bool IsDelinquent(int daysPastDue) => daysPastDue >= ThresholdDays;

    public override string ToString() => "DelinquencyPolicy[thresholdDays=" + ThresholdDays + "]";
}
