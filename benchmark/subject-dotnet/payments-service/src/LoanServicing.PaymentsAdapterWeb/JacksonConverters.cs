using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LoanServicing.PaymentsAdapterWeb;

/// <summary>
/// Reads the optional <c>int</c>, UUID and date members of the request DTOs the way Jackson does (the Java service
/// used Jackson's defaults): a null, an empty or a blank string is "no value", which <c>[Required]</c> then rejects.
/// Every converter reads a missing or unusable value as a <see cref="JsonException"/>.
/// </summary>
internal abstract class JacksonConverter<T> : JsonConverter<T?> where T : struct
{
    public override bool HandleNull => true;

    public override T? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            string text = JavaText.Trim(reader.GetString()!);
            return text.Length == 0 ? null : FromString(text);
        }

        return FromOther(ref reader);
    }

    protected abstract T FromString(string text);

    protected abstract T FromOther(ref Utf8JsonReader reader);

    protected static JsonException Bad(string what, string text) =>
        new("Cannot read " + what + " from '" + text + "'");
}

internal sealed class JacksonInt32Converter : JacksonConverter<int>
{
    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteNumberValue(value.Value);
        }
    }

    protected override int FromString(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw Bad("an int", text);

    protected override int FromOther(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.Number)
        {
            throw new JsonException("Cannot read an int from " + reader.TokenType);
        }

        if (reader.TryGetInt32(out int value))
        {
            return value;
        }

        // A float is cut to an int like Jackson does (ACCEPT_FLOAT_AS_INT); a value out of range is an error.
        double number = reader.GetDouble();
        if (number is < int.MinValue or >= (double)int.MaxValue + 1)
        {
            throw new JsonException("Number out of range of int");
        }

        return (int)Math.Truncate(number);
    }
}

internal sealed class JacksonGuidConverter : JacksonConverter<Guid>
{
    public override void Write(Utf8JsonWriter writer, Guid? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.Value);
        }
    }

    protected override Guid FromString(string text)
    {
        if (text.Length == 36 && Guid.TryParseExact(text, "D", out Guid guid))
        {
            return guid;
        }

        // Jackson also reads a UUID from 16 bytes in Base64 (24 characters).
        if (text.Length == 24)
        {
            Span<byte> bytes = stackalloc byte[18];
            if (Convert.TryFromBase64String(text, bytes, out int written) && written == 16)
            {
                return new Guid(bytes[..16], bigEndian: true);
            }
        }

        throw Bad("a UUID", text);
    }

    protected override Guid FromOther(ref Utf8JsonReader reader) =>
        throw new JsonException("Cannot read a UUID from " + reader.TokenType);
}

internal sealed partial class JacksonDateConverter : JacksonConverter<DateOnly>
{
    private const int EpochDayNumber = 719162;

    public override void Write(Utf8JsonWriter writer, DateOnly? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }

    protected override DateOnly FromString(string text)
    {
        // Jackson reads a date-time string into a LocalDate by dropping the time.
        if (text.Length > 10 && text[10] == 'T')
        {
            if (text.EndsWith('Z'))
            {
                return Iso(text[..10]);
            }

            Match match = DateTimeText().Match(text);
            return match.Success ? Iso(match.Groups[1].Value) : throw Bad("a date", text);
        }

        return Iso(text);
    }

    protected override DateOnly FromOther(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            // An integer is a number of days since 1970-01-01.
            if (!reader.TryGetInt64(out long days) || days is < -EpochDayNumber or > 3652058 - EpochDayNumber)
            {
                throw new JsonException("Day number out of range");
            }

            return DateOnly.FromDayNumber((int)(days + EpochDayNumber));
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            // [year, month, day]
            int[] parts = new int[3];
            for (int i = 0; i < 3; i++)
            {
                if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out parts[i]))
                {
                    throw new JsonException("A date array holds year, month and day");
                }
            }

            if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
            {
                throw new JsonException("A date array holds year, month and day");
            }

            try
            {
                return new DateOnly(parts[0], parts[1], parts[2]);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw Bad("a date", string.Join(",", parts));
            }
        }

        throw new JsonException("Cannot read a date from " + reader.TokenType);
    }

    /// <summary>yyyy-MM-dd with a four-digit year, as <c>ISO_LOCAL_DATE</c>; years after 9999 do not fit a <see cref="DateOnly"/>.</summary>
    private static DateOnly Iso(string text)
    {
        Match match = DateText().Match(text);
        if (match.Success
            && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
        {
            return date;
        }

        throw Bad("a date", text);
    }

    [GeneratedRegex("^[0-9]{4}-[0-9]{2}-[0-9]{2}$")]
    private static partial Regex DateText();

    [GeneratedRegex("^([0-9]{4}-[0-9]{2}-[0-9]{2})T([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9](\\.[0-9]{1,9})?)?$")]
    private static partial Regex DateTimeText();
}

/// <summary>Java's <c>String.trim()</c> removes every character up to the space, not Unicode white space.</summary>
internal static class JavaText
{
    internal static string Trim(string text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && text[start] <= ' ')
        {
            start++;
        }

        while (end > start && text[end - 1] <= ' ')
        {
            end--;
        }

        return text[start..end];
    }
}
