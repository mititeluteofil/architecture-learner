using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>ADR-0016: <c>DATABASE_URL</c> in the contract's form becomes Npgsql connection settings.</summary>
public class DatabaseUrlTest
{
    private static Dictionary<string, string> Translate(string url) =>
        DatabaseUrl.Translate(url).ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public void the_contracts_example_becomes_connection_settings_with_credentials()
    {
        var settings = Translate("postgres://loan_user:loan_pass@postgres:5432/loan_servicing");

        settings.Should().Contain("Host", "postgres").And.Contain("Port", "5432").And.Contain("Database", "loan_servicing")
            .And.Contain("Username", "loan_user").And.Contain("Password", "loan_pass");
        DatabaseUrl.Translate("postgres://loan_user:loan_pass@postgres:5432/loan_servicing").Select(p => p.Key)
            .Should().Equal("Host", "Port", "Database", "Username", "Password");
    }

    [Fact]
    public void the_port_defaults_to_5432_and_the_postgresql_scheme_is_accepted()
    {
        var settings = Translate("postgresql://u:p@db.internal/loans");

        settings.Should().Contain("Host", "db.internal").And.Contain("Port", "5432").And.Contain("Database", "loans");
    }

    [Fact]
    public void query_parameters_are_kept()
    {
        var settings = Translate("postgres://u:p@h:6543/d?sslmode=require");

        settings.Should().Contain("Port", "6543").And.Contain("sslmode", "require");
    }

    [Fact]
    public void percent_encoded_credentials_are_decoded_and_a_plus_stays_a_plus()
    {
        var settings = Translate("postgres://us%40er:p%3Ass+w%2Fd@h/d");

        settings.Should().Contain("Username", "us@er").And.Contain("Password", "p:ss+w/d");
    }

    [Fact]
    public void credentials_are_optional()
    {
        var settings = Translate("postgres://h/d");

        settings.Keys.Should().BeEquivalentTo("Host", "Port", "Database");
    }

    [Fact]
    public void a_user_without_a_password_sets_only_the_username()
    {
        var settings = Translate("postgres://alice@h/d");

        settings.Should().Contain("Username", "alice").And.NotContainKey("Password");
    }

    [Fact]
    public void other_schemes_and_missing_hosts_are_rejected()
    {
        foreach (var url in new[] { "mysql://u:p@h/d", "postgres:///d", "not a url" })
        {
            var act = () => DatabaseUrl.Translate(url);
            act.Should().Throw<ArgumentException>(url);
        }
    }

    [Fact]
    public void the_environment_variable_wins_over_the_configured_connection_string()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Loan"] = "Host=localhost;Database=default",
            ["DATABASE_URL"] = "postgres://u:p@prod:5432/loans",
        }).Build();

        var connectionString = DatabaseUrl.ConnectionString(configuration);

        connectionString.Should().Contain("Host=\"prod\"").And.Contain("Database=\"loans\"").And.Contain("Username=\"u\"");
        connectionString.Should().NotContain("localhost");
    }

    [Fact]
    public void without_the_variable_the_configured_connection_string_is_used_and_without_either_it_fails()
    {
        var configured = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Loan"] = "Host=localhost;Database=default",
        }).Build();
        DatabaseUrl.ConnectionString(configured).Should().Be("Host=localhost;Database=default");

        var act = () => DatabaseUrl.ConnectionString(new ConfigurationBuilder().Build());
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void quotes_in_a_password_survive_the_connection_string()
    {
        var connectionString = DatabaseUrl.ToConnectionString(Translate("postgres://u:a%22b%3Bc@h/d"));

        connectionString.Should().Contain("Password=\"a\"\"b;c\"");
    }
}
