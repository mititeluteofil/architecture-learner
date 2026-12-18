using System.Globalization;
using System.Numerics;

namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Text of a decimal like <c>BigDecimal.toString()</c>: plain notation, except that a value whose exponent is below
/// -6 gets scientific notation (<c>1E-7</c>). The text of an amount reaches API clients in error details.
/// </summary>
public static class DecimalText
{
    public static string Format(decimal value)
    {
        (BigInteger unscaled, int scale) = ExactDecimal.Decompose(value);
        return Format(unscaled, scale);
    }

    /// <summary>The value <c>unscaled × 10^-scale</c>.</summary>
    public static string Format(BigInteger unscaled, int scale)
    {
        string digits = BigInteger.Abs(unscaled).ToString(CultureInfo.InvariantCulture);
        string sign = unscaled.Sign < 0 ? "-" : string.Empty;
        if (scale == 0)
        {
            return sign + digits;
        }

        long adjusted = -(long)scale + (digits.Length - 1);
        if (scale > 0 && adjusted >= -6)
        {
            if (digits.Length <= scale)
            {
                digits = new string('0', scale - digits.Length + 1) + digits;
            }

            return sign + digits[..^scale] + "." + digits[^scale..];
        }

        string mantissa = digits.Length > 1 ? digits[..1] + "." + digits[1..] : digits;
        string exponent = adjusted >= 0 ? "+" + adjusted.ToString(CultureInfo.InvariantCulture) : adjusted.ToString(CultureInfo.InvariantCulture);
        return sign + mantissa + "E" + exponent;
    }
}
