namespace LoanServicing.LoanService.Domain.Model;

public sealed record Delinquent : LoanState
{
    public DateOnly Since { get; }

    public int DaysPastDue { get; }

    public Delinquent(DateOnly since, int daysPastDue)
    {
        if (daysPastDue < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(daysPastDue), daysPastDue, $"daysPastDue must be at least 1 but was {daysPastDue}");
        }

        Since = since;
        DaysPastDue = daysPastDue;
    }
}
