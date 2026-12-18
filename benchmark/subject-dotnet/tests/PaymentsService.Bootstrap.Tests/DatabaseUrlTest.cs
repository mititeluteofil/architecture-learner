using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>ADR-0016: <c>DATABASE_URL</c> in the contract's form becomes Npgsql connection settings; JDBC's currentSchema becomes Search Path.</summary>
public class DatabaseUrlTest
{
    [Fact]
    public void current_schema_becomes_the_search_path()
    {
        var settings = DatabaseUrl.Translate("postgres://payments_user:payments_pass@db:5432/loan_servicing?currentSchema=payments");

        settings.Select(p => p.Key).Should().Equal("Host", "Port", "Database", "Search Path", "Username", "Password");
        settings.Should().Contain(new KeyValuePair<string, string>("Search Path", "payments"));
    }

    [Fact]
    public void database_url_wins_over_the_configured_connection_string()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DATABASE_URL"] = "postgres://u:p@h:6543/d?currentSchema=payments",
            ["ConnectionStrings:Payments"] = "Host=elsewhere",
        }).Build();

        var connectionString = DatabaseUrl.ConnectionString(configuration);

        connectionString.Should().Contain("Host=\"h\"").And.Contain("Search Path=\"payments\"").And.NotContain("elsewhere");
    }

    [Fact]
    public void without_database_url_the_connection_string_is_used_and_without_both_it_fails()
    {
        var configured = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Payments"] = "Host=elsewhere",
        }).Build();
        DatabaseUrl.ConnectionString(configured).Should().Be("Host=elsewhere");

        var act = () => DatabaseUrl.ConnectionString(new ConfigurationBuilder().Build());
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void other_schemes_are_refused()
    {
        var act = () => DatabaseUrl.Translate("mysql://u:p@h/d");
        act.Should().Throw<ArgumentException>();
    }
}
