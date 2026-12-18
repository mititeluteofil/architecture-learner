using DbUp;
using Npgsql;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// Applies the SQL files of <c>infra/docker/db/migrations/payments</c> (ADR-0018). DbUp replaces Flyway: the journal is
/// the <c>schemaversions</c> table of the first schema in the connection string's search path (Flyway's
/// <c>schemas</c> and <c>defaultSchema</c>), created if missing, and a session advisory lock serializes parallel starts.
/// </summary>
public static class PaymentsMigrations
{
    private const long LockKey = 0x504159534D49475L; // "PAYSMIG"

    public static void Apply(string connectionString, string folder)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        ArgumentNullException.ThrowIfNull(folder);
        var schema = SchemaOf(connectionString);
        using var lockConnection = new NpgsqlConnection(connectionString);
        lockConnection.Open();
        Execute(lockConnection, "SELECT pg_advisory_lock(@key)");
        try
        {
            // Like Flyway's createSchemas: only when missing, because the schema's owner has no CREATE on the database.
            if (!SchemaExists(lockConnection, schema))
            {
                Execute(lockConnection, "CREATE SCHEMA " + QuoteIdentifier(schema));
            }

            var builder = DeployChanges.To
                .PostgresqlDatabase(connectionString)
                .WithScriptsFromFileSystem(folder)
                .JournalToPostgresqlTable(schema, "schemaversions")
                .WithTransactionPerScript()
                .WithVariablesDisabled()
                .LogToNowhere();
            // The schema is made sure of above; DbUp's own CREATE SCHEMA IF NOT EXISTS would need CREATE on the database.
            builder.Configure(c => { if (c.ScriptExecutor is DbUp.Support.ScriptExecutor executor) { executor.Schema = null; } });
            var upgrader = builder.Build();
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

    private static string SchemaOf(string connectionString)
    {
        var searchPath = new NpgsqlConnectionStringBuilder(connectionString).SearchPath;
        var first = searchPath?.Split(',', 2)[0].Trim().Trim('"');
        return string.IsNullOrEmpty(first) ? "public" : first;
    }

    private static bool SchemaExists(NpgsqlConnection connection, string schema)
    {
        using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = @name)", connection);
        command.Parameters.AddWithValue("name", schema);
        return (bool)command.ExecuteScalar()!;
    }

    private static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    private static void Execute(NpgsqlConnection connection, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("key", LockKey);
        command.ExecuteNonQuery();
    }
}
