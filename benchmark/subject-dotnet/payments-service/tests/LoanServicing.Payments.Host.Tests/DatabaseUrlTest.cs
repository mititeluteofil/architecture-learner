using FluentAssertions;

namespace LoanServicing.Payments.Host.Tests;

public sealed class DatabaseUrlTest
{
    private const string Key = DatabaseUrl.ConnectionStringKey;

    [Fact]
    public void APostgresUrlBecomesTheConnectionString()
    {
        var properties = DatabaseUrl.Translate("postgres://payments:s%40cret@db.example:5433/loan?sslmode=require");

        properties.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string?>(Key,
            "Host=db.example;Port=5433;Database=loan;Username=payments;Password=s@cret;SSL Mode=Require"));
    }

    [Fact]
    public void AJdbcUrlPassesThroughAndOtherSchemesAreRefused()
    {
        DatabaseUrl.Translate("jdbc:postgresql://h/db").Should().ContainKey(Key).And.HaveCount(1);

        var translate = () => DatabaseUrl.Translate("mysql://h/db");

        translate.Should().Throw<ArgumentException>();
    }
}
