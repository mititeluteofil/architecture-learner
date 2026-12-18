namespace LoanServicing.Loans.Application.Tests.Fixture;

/// <summary>Settable UTC clock for tests.</summary>
public sealed class FixedClock : TimeProvider
{
    private DateTimeOffset _now;

    public FixedClock(DateOnly day)
    {
        SetDay(day);
    }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void SetDay(DateOnly day) => _now = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
}
