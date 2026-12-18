namespace LoanServicing.PaymentsService.Application.Testing;

/// <summary>A clock the test moves by hand.</summary>
public sealed class MutableClock : TimeProvider
{
    private long _ticks;

    public MutableClock(DateTimeOffset start)
    {
        _ticks = start.UtcTicks;
    }

    public static MutableClock At(string instant) => new(DateTimeOffset.Parse(instant));

    public void Advance(TimeSpan duration) => Interlocked.Add(ref _ticks, duration.Ticks);

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
