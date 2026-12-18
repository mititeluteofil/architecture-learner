namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// The system clock with UTC as its local zone. The use cases take "today" in the zone of their clock, and Java's
/// <c>Clock.systemUTC()</c> is UTC; <see cref="TimeProvider.System"/> would use the zone of the machine.
/// </summary>
public sealed class UtcClock : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
