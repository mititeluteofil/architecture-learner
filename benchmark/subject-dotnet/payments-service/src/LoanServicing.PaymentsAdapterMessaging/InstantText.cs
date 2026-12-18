using System.Globalization;
using System.Text;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Formats a time like Java's <c>Instant.toString()</c>: ISO-8601 in UTC, the fraction in groups of three digits.</summary>
internal static class InstantText
{
    internal static string Format(DateTimeOffset time)
    {
        DateTime utc = time.UtcDateTime;
        var text = new StringBuilder(utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture));
        long nanos = (utc.Ticks % TimeSpan.TicksPerSecond) * 100;
        if (nanos != 0)
        {
            string digits = nanos.ToString("D9", CultureInfo.InvariantCulture);
            int length = nanos % 1_000_000 == 0 ? 3 : nanos % 1_000 == 0 ? 6 : 9;
            text.Append('.').Append(digits, 0, length);
        }

        return text.Append('Z').ToString();
    }
}
