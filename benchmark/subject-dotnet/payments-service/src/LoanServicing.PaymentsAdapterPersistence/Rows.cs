using LoanServicing.PaymentsDomain.Model;
using Npgsql;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>Column readers shared by the repositories.</summary>
internal static class Rows
{
    internal static T Get<T>(NpgsqlDataReader rs, string column) => rs.GetFieldValue<T>(rs.GetOrdinal(column));

    internal static string Text(NpgsqlDataReader rs, string column) => rs.GetString(rs.GetOrdinal(column));

    internal static string? NullableText(NpgsqlDataReader rs, string column)
    {
        int ordinal = rs.GetOrdinal(column);
        return rs.IsDBNull(ordinal) ? null : rs.GetString(ordinal);
    }

    /// <summary>Null when the amount column is null. The currency comes from its own column.</summary>
    internal static Money? MoneyOf(NpgsqlDataReader rs, string amountColumn, string currency)
    {
        int ordinal = rs.GetOrdinal(amountColumn);
        return rs.IsDBNull(ordinal) ? null : new Money(rs.GetDecimal(ordinal), Currency.GetInstance(currency.Trim()));
    }

    internal static DateTimeOffset? Instant(NpgsqlDataReader rs, string column)
    {
        int ordinal = rs.GetOrdinal(column);
        return rs.IsDBNull(ordinal) ? null : rs.GetFieldValue<DateTimeOffset>(ordinal);
    }

    /// <summary>A value for a timestamp parameter: UTC, or null.</summary>
    internal static DateTime? Timestamp(DateTimeOffset? instant) => instant?.UtcDateTime;
}
