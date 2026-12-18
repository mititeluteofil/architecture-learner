namespace LoanServicing.Payments.Application.Tests.Fixture;

/// <summary>UTC clock the test moves.</summary>
public sealed class MutableClock : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.Parse("2030-01-15T10:00:00Z");

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public void Advance(TimeSpan duration) => _now += duration;

    public override DateTimeOffset GetUtcNow() => _now;
}
