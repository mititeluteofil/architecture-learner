using System.Numerics;

namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Exact decimal arithmetic on top of <see cref="decimal"/>. Products and sums are computed on the
/// unscaled integers as <see cref="BigInteger"/> and rounded once, so nothing is rounded silently.
/// A result that does not fit in 96 bits throws <see cref="OverflowException"/>.
/// </summary>
internal static class ExactDecimal
{
    private const int MaxScale = 28;
    private static readonly BigInteger MaxMagnitude = (BigInteger.One << 96) - 1;

    internal static (BigInteger Unscaled, int Scale) Decompose(decimal value)
    {
        int[] bits = decimal.GetBits(value);
        BigInteger magnitude = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        int scale = (bits[3] >> 16) & 0xFF;
        return (bits[3] < 0 ? -magnitude : magnitude, scale);
    }

    internal static decimal Compose(BigInteger unscaled, int scale)
    {
        if (scale is < 0 or > MaxScale)
        {
            throw new OverflowException("Scale " + scale + " is outside the range of decimal");
        }

        BigInteger magnitude = BigInteger.Abs(unscaled);
        if (magnitude > MaxMagnitude)
        {
            throw new OverflowException("Value is too large for decimal");
        }

        return new decimal(
            (int)(uint)(magnitude & uint.MaxValue),
            (int)(uint)((magnitude >> 32) & uint.MaxValue),
            (int)(uint)((magnitude >> 64) & uint.MaxValue),
            unscaled.Sign < 0,
            (byte)scale);
    }

    /// <summary>Scale after removing trailing zeros (zero has scale 0), like BigDecimal.stripTrailingZeros().scale().</summary>
    internal static int StrippedScale(decimal value)
    {
        (BigInteger unscaled, int scale) = Decompose(value);
        if (unscaled.IsZero)
        {
            return 0;
        }

        while (scale > 0 && (unscaled % 10).IsZero)
        {
            unscaled /= 10;
            scale--;
        }

        return scale;
    }

    internal static decimal SetScale(decimal value, int scale, RoundingMode mode)
    {
        (BigInteger unscaled, int current) = Decompose(value);
        return Compose(Rescale(unscaled, current, scale, mode), scale);
    }

    internal static decimal Times(decimal left, decimal right, int scale, RoundingMode mode)
    {
        (BigInteger a, int scaleA) = Decompose(left);
        (BigInteger b, int scaleB) = Decompose(right);
        return Compose(Rescale(a * b, scaleA + scaleB, scale, mode), scale);
    }

    internal static decimal Add(decimal left, decimal right)
    {
        (BigInteger a, int scaleA) = Decompose(left);
        (BigInteger b, int scaleB) = Decompose(right);
        int scale = Math.Max(scaleA, scaleB);
        BigInteger sum = (a * BigInteger.Pow(10, scale - scaleA)) + (b * BigInteger.Pow(10, scale - scaleB));
        return Compose(sum, scale);
    }

    internal static BigInteger Rescale(BigInteger unscaled, int current, int target, RoundingMode mode)
    {
        if (target >= current)
        {
            return unscaled * BigInteger.Pow(10, target - current);
        }

        BigInteger divisor = BigInteger.Pow(10, current - target);
        BigInteger quotient = BigInteger.DivRem(unscaled, divisor, out BigInteger remainder);
        if (remainder.IsZero)
        {
            return quotient;
        }

        int sign = unscaled.Sign;
        int half = (BigInteger.Abs(remainder) * 2).CompareTo(divisor);
        bool away = mode switch
        {
            RoundingMode.Up => true,
            RoundingMode.Down => false,
            RoundingMode.Ceiling => sign > 0,
            RoundingMode.Floor => sign < 0,
            RoundingMode.HalfUp => half >= 0,
            RoundingMode.HalfDown => half > 0,
            RoundingMode.HalfEven => half > 0 || (half == 0 && !quotient.IsEven),
            RoundingMode.Unnecessary => throw new ArithmeticException("Rounding necessary"),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
        return away ? quotient + sign : quotient;
    }
}
