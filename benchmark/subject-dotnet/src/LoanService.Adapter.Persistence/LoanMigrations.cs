using DbUp;
using Npgsql;

namespace LoanServicing.LoanService.Adapter.Persistence;

/// <summary>
/// Applies the SQL files of <c>infra/docker/db/migrations/loan</c> (ADR-0018). DbUp replaces Flyway: the journal is
/// the <c>schemaversions</c> table, and a session advisory lock serializes parallel starts as Flyway's lock does.
/// </summary>
public static class LoanMigrations
{
    private const long LockKey = 0x4C4F414E4D49475L; // "LOANMIG"

    public static void Apply(string connectionString, string folder)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(folder);
        using var lockConnection = new NpgsqlConnection(connectionString);
        lockConnection.Open();
        Execute(lockConnection, "SELECT pg_advisory_lock(@key)");
        try
        {
            var upgrader = DeployChanges.To
                .PostgresqlDatabase(connectionString)
                .WithScriptsFromFileSystem(folder)
                .WithTransactionPerScript()
                .WithVariablesDisabled()
                .LogToNowhere()
                .Build();
            var result = upgrader.PerformUpgrade();
            if (!result.Successful)
            {
                throw new InvalidOperationException($"Database migration failed: {result.Error?.Message}", result.Error);
            }
        }
        finally
        {
            Execute(lockConnection, "SELECT pg_advisory_unlock(@key)");
        }
    }

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("key", LockKey);
        command.ExecuteNonQuery();
    }
}
