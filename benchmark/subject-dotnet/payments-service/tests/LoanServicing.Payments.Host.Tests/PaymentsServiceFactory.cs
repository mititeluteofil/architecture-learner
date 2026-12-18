using LoanServicing.Payments.Adapter.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace LoanServicing.Payments.Host.Tests;

/// <summary>
/// The whole application on Kestrel with a random port (a RANDOM_PORT @SpringBootTest equivalent), against one shared
/// throwaway Postgres 16 container (migrated once with the real migrations) and no Kafka: jobs and consumers are off.
/// </summary>
public class PaymentsServiceFactory : WebApplicationFactory<PaymentsServiceApplication>
{
    private const string Schema = "payments";

    private static readonly PostgreSqlContainer Postgres = StartPostgres();

    public PaymentsServiceFactory()
    {
        UseKestrel(0);
        StartServer();
    }

    public PgClient Db => Services.GetRequiredService<PgClient>();

    private static PostgreSqlContainer StartPostgres()
    {
        var container = new PostgreSqlBuilder("postgres:16-alpine").Build();
        container.StartAsync().GetAwaiter().GetResult();
        // Migrated once here: factories in different test classes start in parallel against the same database.
        DatabaseMigrator.Migrate(PaymentsConnectionString(container),
            RepoRoot.Path("infra", "docker", "db", "migrations", "payments"), Schema);
        return container;
    }

    // The payments tables live in their own schema, as in a deployed environment (ADR-0022).
    private static string PaymentsConnectionString(PostgreSqlContainer container) =>
        container.GetConnectionString() + ";Search Path=" + Schema;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("PORT", "0");
        builder.UseSetting("ConnectionStrings:Payments", PaymentsConnectionString(Postgres));
        builder.UseSetting("Payments:Migrations:Enabled", "false");
        builder.UseSetting("Payments:Jobs:Enabled", "false");
        builder.UseSetting("Payments:Consumer:Enabled", "false");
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
