using System.Data.Common;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.LoanBootstrap.Tests;

public class DatabaseUrlTests
{
    private const string Default = "Host=default;Port=5432;Database=default";

    private static DbConnectionStringBuilder Parts(string connectionString) => new() { ConnectionString = connectionString };

    private static string Process(string? databaseUrl)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Loans"] = Default };
        if (databaseUrl is not null)
        {
            settings["DATABASE_URL"] = databaseUrl;
        }

        return DatabaseUrl.ConnectionString(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
    }

    [Fact]
    public void translates_the_contract_url_into_connection_string_parts()
    {
        DbConnectionStringBuilder parts = Parts(Process("postgres://loan:s3cret@db.internal:6543/loans"));

        parts["Host"].Should().Be("db.internal");
        parts["Port"].Should().Be("6543");
        parts["Database"].Should().Be("loans");
        parts["Username"].Should().Be("loan");
        parts["Password"].Should().Be("s3cret");
    }

    [Fact]
    public void decodes_percent_encoded_credentials_and_keeps_a_plus()
    {
        DbConnectionStringBuilder parts = Parts(Process("postgresql://us%40er:p%40ss%3Aw%2Frd+1%25@host/loans?sslmode=require"));

        parts["Host"].Should().Be("host");
        parts["Port"].Should().Be("5432");
        parts["Database"].Should().Be("loans");
        parts["sslmode"].Should().Be("require");
        parts["Username"].Should().Be("us@er");
        parts["Password"].Should().Be("p@ss:w/rd+1%");
    }

    [Fact]
    public void a_missing_variable_leaves_the_defaults_alone()
    {
        Process(null).Should().Be(Default);
    }

    [Fact]
    public void a_blank_variable_is_treated_as_missing()
    {
        Process("  ").Should().Be(Default);
    }

    [Fact]
    public void a_url_without_user_info_sets_only_the_url()
    {
        DbConnectionStringBuilder parts = Parts(Process("postgres://host:5432/loans"));

        parts["Host"].Should().Be("host");
        parts["Database"].Should().Be("loans");
        parts.ContainsKey("Username").Should().BeFalse();
        parts.ContainsKey("Password").Should().BeFalse();
    }

    [Fact]
    public void an_unsupported_url_is_refused_without_echoing_the_password()
    {
        FluentActions.Invoking(() => Process("mysql://user:topsecret@host/db"))
            .Should().Throw<ArgumentException>().Where(e => e.Message.Contains("DATABASE_URL", StringComparison.Ordinal) && !e.Message.Contains("topsecret", StringComparison.Ordinal));
        FluentActions.Invoking(() => Process("postgres://user:topsecret@host"))
            .Should().Throw<ArgumentException>().Where(e => !e.Message.Contains("topsecret", StringComparison.Ordinal));
    }
}
