using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.Loans.Host.Tests;

public sealed class DatabaseUrlTest
{
    private const string Key = DatabaseUrl.ConnectionStringKey;

    [Fact]
    public void TranslatesAPostgresUrlIntoAConnectionString()
    {
        var properties = DatabaseUrl.Translate("postgres://loan:s3cret@db.internal:5433/loandb");

        properties.Should().ContainSingle().Which.Should().Be(
            new KeyValuePair<string, string?>(Key, "Host=db.internal;Port=5433;Database=loandb;Username=loan;Password=s3cret"));
    }

    [Fact]
    public void MapsSslModeAndDecodesCredentials()
    {
        var properties = DatabaseUrl.Translate("postgresql://us%40er:p%3Ass@host/db?sslmode=require");

        properties[Key].Should().Be("Host=host;Database=db;Username=us@er;Password=p:ss;SSL Mode=Require");
    }

    [Fact]
    public void OmitsCredentialsWhenTheUrlHasNone()
    {
        var properties = DatabaseUrl.Translate("postgres://host:5432/db");

        properties[Key].Should().Be("Host=host;Port=5432;Database=db");
    }

    [Fact]
    public void PassesAJdbcUrlAndAKeyValueStringThrough()
    {
        DatabaseUrl.Translate("jdbc:postgresql://h/db")[Key].Should().Be("Host=h;Database=db");
        DatabaseUrl.Translate("Host=h;Database=db;Username=u")[Key].Should().Be("Host=h;Database=db;Username=u");
    }

    [Fact]
    public void RejectsOtherSchemes()
    {
        var translate = () => DatabaseUrl.Translate("mysql://h/db");

        translate.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TheConfigurationSourceOnlyActsWhenDatabaseUrlIsSet()
    {
        var without = new ConfigurationBuilder();
        DatabaseUrl.Apply(without, null);
        without.Build()[Key].Should().BeNull();

        var with = new ConfigurationBuilder();
        DatabaseUrl.Apply(with, "postgres://u:p@h/db");
        with.Build()[Key].Should().Be("Host=h;Database=db;Username=u;Password=p");
    }
}
