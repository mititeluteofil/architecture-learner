namespace LoanServicing.LoanApplication.Tests.Testing;

/// <summary>A clock whose date can be moved by tests. Midnight UTC, and its local zone is UTC.</summary>
public sealed class FixedClock : TimeProvider
{
    private DateTimeOffset _now;

    public FixedClock(DateOnly today)
    {
        SetToday(today);
    }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void SetToday(DateOnly today) => _now = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
}
