using DbUp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// Applies the shared SQL migrations (ADR-0018) before the web server starts, as Flyway did at context refresh.
/// <c>migrations.location</c> is the directory (default: <c>migrations/payments</c> next to the binaries), and
/// <c>migrations.enabled=false</c> turns it off for deployments that run migrations as a separate job.
/// </summary>
public sealed class DatabaseMigrations : IHostedLifecycleService
{
    private readonly IConfiguration _configuration;

    public DatabaseMigrations(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        if (PaymentsSettings.Flag(_configuration, PaymentsSettings.MigrationsEnabled, true))
        {
            Migrate(DatabaseUrl.ConnectionString(_configuration), Location());
        }

        return Task.CompletedTask;
    }

    internal static void Migrate(string connectionString, string directory)
    {
        DbUp.Engine.DatabaseUpgradeResult result = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(directory)
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build()
            .PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException("Database migration failed", result.Error);
        }
    }

    private string Location() =>
        PaymentsSettings.Value(_configuration, PaymentsSettings.MigrationsLocation) ?? Path.Combine(AppContext.BaseDirectory, "migrations", "payments");

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
