using DbUp;
using Npgsql;

namespace LoanServicing.Loans.Adapter.Persistence;

/// <summary>
/// Applies the shared SQL migrations (ADR-0018) with DbUp; the files are the same ones Flyway runs in Java.
/// The journal is DbUp's <c>schemaversions</c> table, not <c>flyway_schema_history</c>. With a schema the schema is
/// created if missing and the journal lives in it; the connection string's <c>Search Path</c> decides where the
/// scripts create their tables.
/// </summary>
public static class DatabaseMigrator
{
    public static void Migrate(string connectionString, string folder, string? schema = null)
    {
        if (schema is not null)
        {
            CreateSchema(connectionString, schema);
        }

        var builder = DeployChanges.To
            .PostgresqlDatabase(connectionString)
            .WithScriptsFromFileSystem(folder)
            .WithTransactionPerScript()
            .LogToNowhere();
        if (schema is not null)
        {
            builder = builder.JournalToPostgresqlTable(schema, "schemaversions");
        }

        var result = builder.Build().PerformUpgrade();
        if (!result.Successful)
        {
            throw new InvalidOperationException("Database migration failed: " + result.Error?.Message, result.Error);
        }
    }

    /// <summary>The connection string with <c>Search Path</c> set, so unqualified table names resolve in the schema.</summary>
    public static string WithSearchPath(string connectionString, string schema) =>
        new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema }.ConnectionString;

    private static void CreateSchema(string connectionString, string schema)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE SCHEMA IF NOT EXISTS " + new NpgsqlCommandBuilder().QuoteIdentifier(schema);
        command.ExecuteNonQuery();
    }
}
