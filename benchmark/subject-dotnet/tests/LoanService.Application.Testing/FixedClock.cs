namespace LoanServicing.LoanService.Application.Testing;

/// <summary>A clock that always reads midnight UTC of one date.</summary>
public static class FixedClock
{
    public static TimeProvider At(DateOnly date) => new Fixed(new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

    private sealed class Fixed(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
