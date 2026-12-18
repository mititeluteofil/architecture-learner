using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class MoneyRoundingVectorsTest
{
    private static IReadOnlyList<(string Id, string Mode, int Scale, string Input, string Expected)> Load()
    {
        var dir = Environment.GetEnvironmentVariable("VECTORS_DIR") ?? Path.Combine(AppContext.BaseDirectory, "vectors");
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "money-rounding.json")));
        return doc.RootElement.GetProperty("cases").EnumerateArray()
            .Where(c => c.GetProperty("op").GetString() == "round")
            .Select(c => (
                c.GetProperty("id").GetString()!,
                c.GetProperty("mode").GetString()!,
                c.GetProperty("scale").GetInt32(),
                c.GetProperty("input").GetString()!,
                c.GetProperty("expected").GetString()!))
            .ToList();
    }

    public static TheoryData<string, string, int, string, string> Vectors()
    {
        var data = new TheoryData<string, string, int, string, string>();
        foreach (var v in Load())
        {
            data.Add(v.Id, v.Mode, v.Scale, v.Input, v.Expected);
        }

        return data;
    }

    private static MidpointRounding Map(string mode) => mode switch
    {
        "HALF_UP" => MidpointRounding.AwayFromZero,
        "HALF_EVEN" => MidpointRounding.ToEven,
        "DOWN" => MidpointRounding.ToZero,
        "CEILING" => MidpointRounding.ToPositiveInfinity,
        "FLOOR" => MidpointRounding.ToNegativeInfinity,
        _ => throw new NotSupportedException($"No MidpointRounding equivalent for {mode}"),
    };

    [Fact(DisplayName = "all 15 cases are loaded")]
    public void Loads_all_cases() => Load().Should().HaveCount(15);

    [Theory]
    [MemberData(nameof(Vectors))]
    public void Rounds_as_expected(string id, string mode, int scale, string input, string expected)
    {
        id.Should().NotBeNullOrEmpty();
        var currency = Currency.GetInstance(scale == 2 ? "EUR" : "JPY");
        var one = new Money(1m, currency);
        var rounded = one.Times(decimal.Parse(input, CultureInfo.InvariantCulture), Map(mode));
        rounded.Amount.Should().Be(decimal.Parse(expected, CultureInfo.InvariantCulture));
    }
}
