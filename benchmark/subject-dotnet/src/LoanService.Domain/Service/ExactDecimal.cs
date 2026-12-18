using System.Numerics;

namespace LoanServicing.LoanService.Domain.Service;

/// <summary>
/// Arbitrary-precision decimal (unscaled <see cref="BigInteger"/> plus scale) with just what
/// <see cref="ScheduleCalculator"/> needs. Java's <c>BigDecimal</c> at DECIMAL128 keeps 34 significant
/// digits, more than <c>decimal</c>'s 28-29, which changes results that land on a rounding midpoint.
/// Rounding is always HALF_EVEN.
/// </summary>
internal readonly struct ExactDecimal
{
    private readonly BigInteger _unscaled;
    private readonly int _scale;

    private ExactDecimal(BigInteger unscaled, int scale)
    {
        _unscaled = unscaled;
        _scale = scale;
    }

    public static ExactDecimal FromDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var magnitude = (BigInteger)new UInt128(
            (ulong)(uint)bits[2], ((ulong)(uint)bits[1] << 32) | (uint)bits[0]);
        var negative = (bits[3] & int.MinValue) != 0;
        var scale = (bits[3] >> 16) & 0xFF;
        return new ExactDecimal(negative ? -magnitude : magnitude, scale);
    }

    public ExactDecimal Add(ExactDecimal other)
    {
        var scale = Math.Max(_scale, other._scale);
        return new ExactDecimal(Rescale(_unscaled, scale - _scale) + Rescale(other._unscaled, scale - other._scale), scale);
    }

    public ExactDecimal Multiply(ExactDecimal other) =>
        new(_unscaled * other._unscaled, _scale + other._scale);

    /// <summary>Exact product rounded to <paramref name="precision"/> significant digits.</summary>
    public ExactDecimal Multiply(ExactDecimal other, int precision) => Multiply(other).RoundToPrecision(precision);

    /// <summary>Quotient rounded to <paramref name="precision"/> significant digits.</summary>
    public ExactDecimal Divide(ExactDecimal other, int precision)
    {
        if (other._unscaled.IsZero)
        {
            throw new DivideByZeroException();
        }

        if (_unscaled.IsZero)
        {
            return new ExactDecimal(BigInteger.Zero, 0);
        }

        var negative = _unscaled.Sign != other._unscaled.Sign;
        var n = BigInteger.Abs(_unscaled);
        var d = BigInteger.Abs(other._unscaled);

        // value = n / d * 10^(s2 - s1); pick k so that q = n * 10^k / d has at least precision + 1 digits.
        var k = precision + 1 - Digits(n) + Digits(d);
        var scaledN = k >= 0 ? n * Pow10(k) : n;
        var scaledD = k >= 0 ? d : d * Pow10(-k);
        var q = BigInteger.DivRem(scaledN, scaledD, out var rem);
        var scale = k - (other._scale - _scale);

        var drop = Digits(q) - precision;
        if (drop > 0)
        {
            var divisor = Pow10(drop);
            var kept = BigInteger.DivRem(q, divisor, out var dropped);
            var twice = dropped * 2;
            var cmp = twice.CompareTo(divisor);
            if (cmp > 0 || (cmp == 0 && (!rem.IsZero || !kept.IsEven)))
            {
                kept += 1;
            }

            q = kept;
            scale -= drop;
        }

        return new ExactDecimal(negative ? -q : q, scale);
    }

    /// <summary>Rounds to <paramref name="scale"/> decimals (HALF_EVEN) and converts.</summary>
    public decimal ToDecimal(int scale)
    {
        var shift = _scale - scale;
        var value = shift <= 0 ? _unscaled * Pow10(-shift) : DivideRoundHalfEven(_unscaled, Pow10(shift));
        var magnitude = BigInteger.Abs(value);
        var bits = (UInt128)magnitude;
        return new decimal(
            (int)(uint)bits, (int)(uint)(bits >> 32), (int)(uint)(bits >> 64), value.Sign < 0, (byte)scale);
    }

    private ExactDecimal RoundToPrecision(int precision)
    {
        var drop = Digits(_unscaled) - precision;
        if (drop <= 0)
        {
            return this;
        }

        return new ExactDecimal(DivideRoundHalfEven(_unscaled, Pow10(drop)), _scale - drop);
    }

    private static BigInteger DivideRoundHalfEven(BigInteger value, BigInteger divisor)
    {
        var quotient = BigInteger.DivRem(BigInteger.Abs(value), divisor, out var remainder);
        var cmp = (remainder * 2).CompareTo(divisor);
        if (cmp > 0 || (cmp == 0 && !quotient.IsEven))
        {
            quotient += 1;
        }

        return value.Sign < 0 ? -quotient : quotient;
    }

    private static BigInteger Rescale(BigInteger value, int extraScale) => value * Pow10(extraScale);

    private static BigInteger Pow10(int exponent) => BigInteger.Pow(10, exponent);

    private static int Digits(BigInteger value) => value.IsZero ? 1 : BigInteger.Abs(value).ToString().Length;
}
