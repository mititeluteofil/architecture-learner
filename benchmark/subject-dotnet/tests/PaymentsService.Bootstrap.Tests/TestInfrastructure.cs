using Npgsql;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>
/// One Postgres 16 and one Kafka 3.8.0 per test run, started on first use and removed by Testcontainers' reaper.
/// The database has two users, as in ADR-0022: <c>loan_user</c> (the container's owner) for loan-service and
/// <c>payments_user</c>, who owns only the <c>payments</c> schema, for payments-service.
/// </summary>
internal static class TestInfrastructure
{
    internal const string PaymentsUser = "payments_user";
    internal const string PaymentsPassword = "payments_pass";

    private static readonly Lock Gate = new();
    private static readonly PostgreSqlContainer Postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("loan_servicing").WithUsername("loan_user").WithPassword("loan_pass").Build();
    private static readonly KafkaContainer Kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();

    private static bool _started;

    internal static void Start()
    {
        lock (Gate)
        {
            if (_started)
            {
                return;
            }

            Task.WaitAll(Postgres.StartAsync(), Kafka.StartAsync());
            using var connection = new NpgsqlConnection(OwnerConnectionString());
            connection.Open();
            foreach (var sql in new[]
                     {
                         $"CREATE ROLE {PaymentsUser} LOGIN PASSWORD '{PaymentsPassword}'",
                         $"CREATE SCHEMA payments AUTHORIZATION {PaymentsUser}",
                         $"ALTER ROLE {PaymentsUser} SET search_path TO payments",
                     })
            {
                using var command = new NpgsqlCommand(sql, connection);
                command.ExecuteNonQuery();
            }

            _started = true;
        }
    }

    /// <summary>Where the real migrations of a context were copied to.</summary>
    internal static string Migrations(string context) => Path.Combine(AppContext.BaseDirectory, "migrations", context);

    /// <summary>The contract's form (infra/CONTRACT.md) for loan-service.</summary>
    internal static string LoanDatabaseUrl() => Url("loan_user", "loan_pass", "");

    /// <summary>The same for payments-service: its own user, and its own schema as the default.</summary>
    internal static string PaymentsDatabaseUrl() => Url(PaymentsUser, PaymentsPassword, "?currentSchema=payments");

    private static string Url(string user, string password, string query)
    {
        Start();
        return $"postgres://{user}:{password}@{Postgres.Hostname}:{Postgres.GetMappedPublicPort(5432)}/loan_servicing{query}";
    }

    /// <summary>A connection of the container's owner, for looking at both services' tables.</summary>
    internal static NpgsqlConnection OwnerConnection()
    {
        Start();
        var connection = new NpgsqlConnection(OwnerConnectionString());
        connection.Open();
        return connection;
    }

    internal static NpgsqlConnection PaymentsConnection()
    {
        Start();
        var connection = new NpgsqlConnection(OwnerConnectionString("payments_user", PaymentsPassword));
        connection.Open();
        return connection;
    }

    /// <summary>The loan-service connection string (owner), for applying the loan migrations.</summary>
    internal static string OwnerConnectionString(string user = "loan_user", string password = "loan_pass") =>
        $"Host={Postgres.Hostname};Port={Postgres.GetMappedPublicPort(5432)};Database=loan_servicing;Username={user};Password={password}";

    internal static string KafkaBootstrapServers()
    {
        Start();
        return Kafka.GetBootstrapAddress();
    }
}
