using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class MoneyRoundingVectorsTests
{
    private static string VectorPath(string file) => Path.Combine(AppContext.BaseDirectory, "Vectors", file);

    public static TheoryData<string> Rows()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(VectorPath("money-rounding.json")));
        doc.RootElement.GetArrayLength().Should().BeGreaterThan(0);
        var data = new TheoryData<string>();
        foreach (JsonElement row in doc.RootElement.EnumerateArray())
        {
            data.Add(row.GetRawText());
        }

        return data;
    }

    public static TheoryData<string> SpecCases()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(VectorPath("money-rounding-spec.json")));
        var data = new TheoryData<string>();
        foreach (JsonElement row in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            data.Add(row.GetRawText());
        }

        return data;
    }

    private static decimal Dec(string v) => decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture);

    [Theory]
    [MemberData(nameof(Rows))]
    public void vectors(string rowJson)
    {
        using JsonDocument doc = JsonDocument.Parse(rowJson);
        JsonElement row = doc.RootElement;
        var c = Currency.GetInstance(row.GetProperty("currency").GetString()!);
        var input = new Money(Dec(row.GetProperty("amount").GetString()!), c);
        string expected = row.GetProperty("expected").GetString()!;

        Money result = input.Times(Dec(row.GetProperty("factor").GetString()!), RoundingModes.Parse(row.GetProperty("mode").GetString()!));

        result.Should().Be(new Money(Dec(expected), c));
        result.Amount.ToString(CultureInfo.InvariantCulture).Should().Be(expected);
    }

    [Fact]
    public void vector_files_are_present_and_non_empty()
    {
        Rows().Should().HaveCount(24);
        SpecCases().Should().HaveCount(15);
    }

    [Theory]
    [MemberData(nameof(SpecCases))]
    public void spec_vectors(string caseJson)
    {
        using JsonDocument doc = JsonDocument.Parse(caseJson);
        JsonElement c = doc.RootElement;
        c.GetProperty("op").GetString().Should().Be("round");
        string expected = c.GetProperty("expected").GetString()!;

        decimal result = ExactDecimal.SetScale(
            Dec(c.GetProperty("input").GetString()!),
            c.GetProperty("scale").GetInt32(),
            RoundingModes.Parse(c.GetProperty("mode").GetString()!));

        result.ToString(CultureInfo.InvariantCulture).Should().Be(expected);
    }
}
