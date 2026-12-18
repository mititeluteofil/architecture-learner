namespace LoanServicing.Payments.Application.Service;

internal static class TimeProviderExtensions
{
    /// <summary>The clock's local date, like Java LocalDate.now(clock); respects the clock's zone.</summary>
    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
}
