using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

/// <summary>Drives Money.Times from curriculum/vectors/money-rounding.json (scale 2 = EUR, scale 0 = JPY).</summary>
public class MoneyRoundingVectorsTest
{
    public static TheoryData<string, string, int, string, string> Vectors()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "vectors", "money-rounding.json");
        File.Exists(path).Should().BeTrue("money-rounding.json must be next to the test assembly");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var data = new TheoryData<string, string, int, string, string>();
        var count = 0;
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            data.Add(
                c.GetProperty("id").GetString()!,
                c.GetProperty("mode").GetString()!,
                c.GetProperty("scale").GetInt32(),
                c.GetProperty("input").GetString()!,
                c.GetProperty("expected").GetString()!);
            count++;
        }

        count.Should().Be(15);
        return data;
    }

    private static MidpointRounding ModeOf(string mode) => mode switch
    {
        "HALF_UP" => MidpointRounding.AwayFromZero,
        "HALF_EVEN" => MidpointRounding.ToEven,
        "DOWN" => MidpointRounding.ToZero,
        "FLOOR" => MidpointRounding.ToNegativeInfinity,
        "CEILING" => MidpointRounding.ToPositiveInfinity,
        _ => throw new ArgumentException($"Unsupported rounding mode {mode}"),
    };

    [Theory]
    [MemberData(nameof(Vectors))]
    public void times_matches_vector(string id, string mode, int scale, string input, string expected)
    {
        id.Should().NotBeNullOrEmpty();
        var currency = Currency.Of(scale == 0 ? "JPY" : "EUR");
        currency.DefaultFractionDigits.Should().Be(scale);
        var one = new Money(1m, currency);

        var result = one.Times(decimal.Parse(input, CultureInfo.InvariantCulture), ModeOf(mode));

        result.Amount.Should().Be(decimal.Parse(expected, CultureInfo.InvariantCulture));
        ((int)result.Amount.Scale).Should().Be(scale);
    }
}
