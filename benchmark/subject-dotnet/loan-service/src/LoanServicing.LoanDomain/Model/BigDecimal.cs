using System.Globalization;
using System.Numerics;

namespace LoanServicing.LoanDomain.Model;

/// <summary>
/// Arbitrary-precision decimal (unscaled integer and scale), the subset of java.math.BigDecimal that the schedule
/// maths needs. <see cref="decimal"/> has 28-29 digits, Java's DECIMAL128 has 34, so the annuity formula runs on this.
/// </summary>
internal readonly struct BigDecimal : IEquatable<BigDecimal>, IComparable<BigDecimal>
{
    /// <summary>Precision of java.math.MathContext.DECIMAL128.</summary>
    internal const int Decimal128 = 34;

    internal static readonly BigDecimal Zero = new(BigInteger.Zero, 0);
    internal static readonly BigDecimal One = new(BigInteger.One, 0);

    internal BigDecimal(BigInteger unscaled, int scale)
    {
        Unscaled = unscaled;
        Scale = scale;
    }

    internal BigInteger Unscaled { get; }

    internal int Scale { get; }

    internal int Signum => Unscaled.Sign;

    internal static BigDecimal FromDecimal(decimal value)
    {
        (BigInteger unscaled, int scale) = ExactDecimal.Decompose(value);
        return new BigDecimal(unscaled, scale);
    }

    internal static BigDecimal FromInt(int value) => new(value, 0);

    public static bool operator ==(BigDecimal left, BigDecimal right) => left.Equals(right);

    public static bool operator !=(BigDecimal left, BigDecimal right) => !left.Equals(right);

    internal decimal ToDecimal() => ExactDecimal.Compose(Unscaled, Scale);

    internal BigDecimal Add(BigDecimal other)
    {
        int scale = Math.Max(Scale, other.Scale);
        return new BigDecimal(Align(scale) + other.Align(scale), scale);
    }

    internal BigDecimal Subtract(BigDecimal other) => Add(other.Negate());

    internal BigDecimal Negate() => new(-Unscaled, Scale);

    internal BigDecimal Multiply(BigDecimal other) => new(Unscaled * other.Unscaled, Scale + other.Scale);

    /// <summary>Exact product rounded HALF_EVEN to <paramref name="precision"/> digits (BigDecimal.multiply(x, mc)).</summary>
    internal BigDecimal Multiply(BigDecimal other, int precision) => Multiply(other).RoundToPrecision(precision);

    internal BigDecimal Max(BigDecimal other) => CompareTo(other) >= 0 ? this : other;

    internal BigDecimal SetScale(int scale, RoundingMode mode) =>
        new(ExactDecimal.Rescale(Unscaled, Scale, scale, mode), scale);

    /// <summary>
    /// Quotient rounded HALF_EVEN to <paramref name="precision"/> digits, like BigDecimal.divide(x, mc): an exact
    /// quotient keeps trailing zeros only down to the preferred scale (this.scale - other.scale).
    /// </summary>
    internal BigDecimal Divide(BigDecimal other, int precision)
    {
        if (other.Unscaled.IsZero)
        {
            throw new DivideByZeroException();
        }

        int preferred = Scale - other.Scale;
        if (Unscaled.IsZero)
        {
            return new BigDecimal(BigInteger.Zero, preferred);
        }

        BigInteger dividend = BigInteger.Abs(Unscaled);
        BigInteger divisor = BigInteger.Abs(other.Unscaled);
        int shift = Math.Max(0, precision + 2 + DigitCount(divisor) - DigitCount(dividend));
        BigInteger quotient = BigInteger.DivRem(dividend * BigInteger.Pow(10, shift), divisor, out BigInteger remainder);
        int sign = Unscaled.Sign * other.Unscaled.Sign;
        int scale = preferred + shift;

        if (remainder.IsZero)
        {
            while (scale > preferred && (quotient % 10).IsZero)
            {
                quotient /= 10;
                scale--;
            }

            return new BigDecimal(sign * quotient, scale).RoundToPrecision(precision);
        }

        // A sticky digit below the rounding position makes a single HALF_EVEN rounding exact.
        return new BigDecimal(sign * ((quotient * 10) + 1), scale + 1).RoundToPrecision(precision);
    }

    /// <summary>BigDecimal.pow(n, mc): the X3.274 algorithm of the JDK, n between 1 and 999999999.</summary>
    internal BigDecimal Pow(int n, int precision)
    {
        if (n is < 0 or > 999_999_999)
        {
            throw new ArithmeticException("Invalid operation");
        }

        if (n == 0)
        {
            return One;
        }

        int exponentLength = DigitCount(n);
        if (exponentLength > precision)
        {
            throw new ArithmeticException("Invalid operation");
        }

        int working = precision + exponentLength + 1;
        BigDecimal acc = One;
        bool seenBit = false;
        int mag = n;
        for (int i = 1; ; i++)
        {
            mag += mag;
            if (mag < 0)
            {
                seenBit = true;
                acc = acc.Multiply(this, working);
            }

            if (i == 31)
            {
                break;
            }

            if (seenBit)
            {
                acc = acc.Multiply(acc, working);
            }
        }

        return acc.RoundToPrecision(precision);
    }

    public int CompareTo(BigDecimal other)
    {
        int scale = Math.Max(Scale, other.Scale);
        return Align(scale).CompareTo(other.Align(scale));
    }

    /// <summary>Numeric equality, like BigDecimal.compareTo; use <see cref="Scale"/> to tell 1.0 from 1.</summary>
    public bool Equals(BigDecimal other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is BigDecimal other && Equals(other);

    public override int GetHashCode()
    {
        BigInteger unscaled = Unscaled;
        int scale = Scale;
        while (!unscaled.IsZero && (unscaled % 10).IsZero)
        {
            unscaled /= 10;
            scale--;
        }

        return unscaled.IsZero ? 0 : HashCode.Combine(unscaled, scale);
    }

    /// <summary>Plain notation, never an exponent.</summary>
    public override string ToString()
    {
        string digits = BigInteger.Abs(Unscaled).ToString(CultureInfo.InvariantCulture);
        string sign = Unscaled.Sign < 0 ? "-" : string.Empty;
        if (Scale <= 0)
        {
            return Unscaled.IsZero ? "0" : sign + digits + new string('0', -Scale);
        }

        if (digits.Length <= Scale)
        {
            digits = new string('0', Scale - digits.Length + 1) + digits;
        }

        return sign + digits[..^Scale] + "." + digits[^Scale..];
    }

    internal static int DigitCount(BigInteger value)
    {
        BigInteger abs = BigInteger.Abs(value);
        if (abs.IsZero)
        {
            return 1;
        }

        int digits = (int)Math.Floor(BigInteger.Log10(abs)) + 1;
        if (abs >= BigInteger.Pow(10, digits))
        {
            digits++;
        }
        else if (digits > 1 && abs < BigInteger.Pow(10, digits - 1))
        {
            digits--;
        }

        return digits;
    }

    private BigInteger Align(int scale) => Unscaled * BigInteger.Pow(10, scale - Scale);

    private BigDecimal RoundToPrecision(int precision)
    {
        BigDecimal current = this;
        while (true)
        {
            int drop = DigitCount(current.Unscaled) - precision;
            if (drop <= 0)
            {
                return current;
            }

            int scale = current.Scale - drop;
            current = new BigDecimal(ExactDecimal.Rescale(current.Unscaled, current.Scale, scale, RoundingMode.HalfEven), scale);
        }
    }
}
