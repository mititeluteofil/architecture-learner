using LoanServicing.Loans.Adapter.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace LoanServicing.Loans.Host.Tests;

/// <summary>
/// The whole application on Kestrel with a random port (a RANDOM_PORT @SpringBootTest equivalent), against one shared
/// throwaway Postgres 16 container (migrated once with the real migrations) and no Kafka: the relay is off.
/// </summary>
public class LoanServiceFactory : WebApplicationFactory<Program>
{
    private const string Schema = "loan";

    private static readonly PostgreSqlContainer Postgres = StartPostgres();

    private readonly string? _kafkaBootstrapServers;

    public LoanServiceFactory() : this(null)
    {
    }

    /// <summary>With a broker: the relay is still off, but <c>OutboxRelay.Poll()</c> can be called by hand.</summary>
    protected LoanServiceFactory(string? kafkaBootstrapServers)
    {
        _kafkaBootstrapServers = kafkaBootstrapServers;
        UseKestrel(0);
        StartServer();
    }

    public PgClient Db => Services.GetRequiredService<PgClient>();

    private static PostgreSqlContainer StartPostgres()
    {
        var container = new PostgreSqlBuilder("postgres:16-alpine").Build();
        container.StartAsync().GetAwaiter().GetResult();
        // Migrated once here: factories in different test classes start in parallel against the same database.
        DatabaseMigrator.Migrate(LoanConnectionString(container),
            RepoRoot.Path("infra", "docker", "db", "migrations", "loan"), Schema);
        return container;
    }

    // The loan tables live in their own schema, as in a deployed environment (ADR-0022).
    private static string LoanConnectionString(PostgreSqlContainer container) =>
        container.GetConnectionString() + ";Search Path=" + Schema;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("PORT", "0");
        builder.UseSetting("ConnectionStrings:Loan", LoanConnectionString(Postgres));
        builder.UseSetting("Loan:Migrations:Enabled", "false");
        builder.UseSetting("Loan:Migrations:Location",
            RepoRoot.Path("infra", "docker", "db", "migrations", "loan"));
        builder.UseSetting("Loan:Outbox:Relay:Enabled", "false");
        builder.UseSetting("Loan:Consumer:Enabled", "false");
        if (_kafkaBootstrapServers is not null)
        {
            builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", _kafkaBootstrapServers);
        }
    }
}

/// <summary>Finds the repository root by walking up to the solution file.</summary>
internal static class RepoRoot
{
    public static string Path(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return System.IO.Path.Combine(
            [dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"), .. parts]);
    }
}
