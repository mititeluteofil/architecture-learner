namespace LoanServicing.LoanApplication.Service;

internal static class TimeProviderExtensions
{
    /// <summary>The date on the provider's clock in its own time zone, like LocalDate.now(clock).</summary>
    internal static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
}
