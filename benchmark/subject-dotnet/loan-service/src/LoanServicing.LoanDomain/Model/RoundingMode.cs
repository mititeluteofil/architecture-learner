namespace LoanServicing.LoanDomain.Model;

/// <summary>The eight rounding modes of java.math.RoundingMode.</summary>
public enum RoundingMode
{
    Up,
    Down,
    Ceiling,
    Floor,
    HalfUp,
    HalfDown,
    HalfEven,
    Unnecessary,
}

public static class RoundingModes
{
    private static readonly Dictionary<string, RoundingMode> ByName = new(StringComparer.Ordinal)
    {
        ["UP"] = RoundingMode.Up,
        ["DOWN"] = RoundingMode.Down,
        ["CEILING"] = RoundingMode.Ceiling,
        ["FLOOR"] = RoundingMode.Floor,
        ["HALF_UP"] = RoundingMode.HalfUp,
        ["HALF_DOWN"] = RoundingMode.HalfDown,
        ["HALF_EVEN"] = RoundingMode.HalfEven,
        ["UNNECESSARY"] = RoundingMode.Unnecessary,
    };

    /// <summary>Parses a Java mode name such as HALF_EVEN.</summary>
    public static RoundingMode Parse(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return ByName.TryGetValue(name, out RoundingMode mode)
            ? mode
            : throw new ArgumentException("No enum constant RoundingMode." + name);
    }
}
