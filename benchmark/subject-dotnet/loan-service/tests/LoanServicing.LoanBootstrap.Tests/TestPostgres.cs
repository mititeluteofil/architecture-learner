using Npgsql;
using Testcontainers.PostgreSql;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>One Postgres 16 container for the whole test run. The service migrates it itself, with the real SQL files.</summary>
internal static class TestPostgres
{
    private static readonly Lazy<(string ConnectionString, string Url)> Started = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static string ConnectionString => Started.Value.ConnectionString;

    /// <summary>The runtime contract's <c>DATABASE_URL</c>: <c>postgres://user:password@host:port/database</c>.</summary>
    internal static string Url => Started.Value.Url;

    internal static NpgsqlDataSource DataSource() => NpgsqlDataSource.Create(ConnectionString);

    private static (string, string) Start()
    {
        var container = new PostgreSqlBuilder("postgres:16-alpine").Build();
        container.StartAsync().GetAwaiter().GetResult();
        string connectionString = container.GetConnectionString();
        // Migrate before any test touches the database, as Flyway does when a Spring test context starts: some test
        // classes run SQL in their constructors before they start the service, and the class order is not fixed.
        DatabaseMigrations.Migrate(connectionString, Path.Combine(AppContext.BaseDirectory, "migrations", "loan"));
        var parts = new NpgsqlConnectionStringBuilder(connectionString);
        string url = "postgres://" + Uri.EscapeDataString(parts.Username!) + ":" + Uri.EscapeDataString(parts.Password!)
            + "@" + parts.Host + ":" + parts.Port + "/" + Uri.EscapeDataString(parts.Database!);
        return (connectionString, url);
    }
}
