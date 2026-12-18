using DbUp;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Applies the shared SQL migrations (ADR-0018) with DbUp; the files are the same ones Flyway runs in Java.
/// The journal is DbUp's <c>schemaversions</c> table, not <c>flyway_schema_history</c>.
/// </summary>
public static class DatabaseMigrator
{
    public static void Migrate(string connectionString, string folder)
    {
        var upgrader = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(folder)
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build();
        var result = upgrader.PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException("Database migration failed: " + result.Error?.Message, result.Error);
        }
    }
}
